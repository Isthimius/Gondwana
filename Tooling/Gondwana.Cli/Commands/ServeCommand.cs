using System.ComponentModel;
using System.Net;
using System.Text.RegularExpressions;
using Gondwana.Tooling.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands;

internal sealed class ServeCommand : AsyncCommand<ServeCommand.Settings>
{
    /// <summary>
    /// Defines command-line settings for ServeCommand.
    /// </summary>
    public sealed class Settings : ProjectSettings
    {
        /// <summary>
        /// Gets or sets the port.
        /// </summary>
        [CommandOption("--port <PORT>")]
        [Description("Local HTTP port.")]
        [DefaultValue(5000)]
        public int Port { get; init; } = 5000;

        /// <summary>
        /// Gets or sets whether no open is enabled.
        /// </summary>
        [CommandOption("--no-open")]
        [Description("Do not launch the browser.")]
        public bool NoOpen { get; init; }

        /// <summary>
        /// Gets or sets the configuration.
        /// </summary>
        [CommandOption("-c|--configuration <NAME>")]
        [Description("Configuration of the existing published output.")]
        [DefaultValue("Release")]
        public string Configuration { get; init; } = "Release";

        /// <summary>
        /// Gets or sets the framework.
        /// </summary>
        [CommandOption("-f|--framework <TFM>")]
        [Description("Published browser target framework (auto-detected when unambiguous).")]
        public string? Framework { get; init; }

        /// <summary>
        /// Gets or sets the root.
        /// </summary>
        [CommandOption("--root <PATH>")]
        [Description("Explicit published wwwroot, for custom publish output paths.")]
        public string? Root { get; init; }
    }

    internal static string ResolveRoot(Settings settings)
    {
        if (settings.Root is not null)
        {
            if (settings.Project is not null)
                throw new ArgumentException("Choose --root or --project, not both.");

            var root = Path.GetFullPath(settings.Root);

            if (!File.Exists(Path.Combine(root, "index.html")))
                throw new InvalidOperationException("--root must contain a published index.html.");

            return root;
        }

        if (!ProjectHelper.TryResolveProject(settings.Project, out var project, out var error, ProjectTarget.Browser))
            throw new InvalidOperationException(error);

        if (!ProjectHelper.TryResolveBrowserFramework(
                project!,
                settings.Framework,
                out var framework,
                out error))
            throw new InvalidOperationException(error);

        return ProjectHelper.TryLocateBlazorPublishRoot(project!, settings.Configuration, framework)
               ?? throw new InvalidOperationException(
                   "No published browser wwwroot found. Run 'gondwana publish blazor' first, or specify --root for custom output.");
    }

    /// <inheritdoc/>
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            if (settings.Port is < 1 or > 65535)
                throw new ArgumentException("Port must be between 1 and 65535.");

            var root = ResolveRoot(settings);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            ConsoleCancelEventHandler handler = (_, e) =>
            {
                e.Cancel = true;
                stop.Cancel();
            };

            Console.CancelKeyPress += handler;

            try
            {
                await PublishedServer.Run(
                    root,
                    settings.Port,
                    url =>
                    {
                        AnsiConsole.WriteLine($"Serving {root} at {url} (Ctrl+C to stop)");

                        if (!settings.NoOpen)
                            ProcessHelper.OpenBrowser(url);
                    },
                    stop.Token);
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }
}

internal static class PublishedServer
{
    internal sealed record PublishedFile(string RelativePath, string FullPath);

    internal static IReadOnlyDictionary<string, PublishedFile> IndexFiles(string root)
    {
        var files = new Dictionary<string, PublishedFile>(StringComparer.Ordinal);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };

        foreach (var file in Directory.EnumerateFiles(root, "*", options))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            files.Add(relative, new PublishedFile(relative, SafeFilePath.Resolve(root, relative)));
        }

        return files;
    }

    internal static string BasePath(string root)
    {
        var html = File.ReadAllText(Path.Combine(root, "index.html"));
        var match = Regex.Match(html, "<base\\b[^>]*\\bhref\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase);
        var value = match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : "/";

        if (value is "" or "." or "./" or "/")
            return "/";

        if (!value.StartsWith('/') || value.StartsWith("//") || value.Contains('?') || value.Contains('#'))
            throw new InvalidOperationException(
                "Published base href must be '/' or a local absolute path. Republish with --base-href / for local serving.");

        SafeFilePath.ValidateRelative(Uri.UnescapeDataString(value.Trim('/')));
        return value.TrimEnd('/') + "/";
    }

    /// <summary>
    /// Runs the command using the supplied settings.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="port">The port.</param>
    /// <param name="ready">The ready.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task that represents completion of the operation.</returns>
    public static async Task Run(
        string root,
        int port,
        Action<string> ready,
        CancellationToken cancellationToken)
    {
        var basePath = BasePath(root);
        var files = IndexFiles(root);
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        using var registration = cancellationToken.Register(listener.Stop);
        var requests = new List<Task>();

        try
        {
            ready($"http://localhost:{port}{basePath}");

            while (!cancellationToken.IsCancellationRequested)
            {
                var context = await listener.GetContextAsync().WaitAsync(cancellationToken);
                requests.RemoveAll(t => t.IsCompleted);

                requests.Add(
                    Respond(
                        context,
                        root,
                        basePath,
                        files,
                        cancellationToken));
            }
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested &&
                                   ex is HttpListenerException or ObjectDisposedException or OperationCanceledException)
        {
        }
        finally
        {
            listener.Stop();
            await Task.WhenAll(requests);
        }
    }

    private static async Task Respond(
        HttpListenerContext context,
        string root,
        string basePath,
        IReadOnlyDictionary<string, PublishedFile> files,
        CancellationToken cancellationToken)
    {
        var response = context.Response;

        try
        {
            response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
            response.Headers["Cross-Origin-Embedder-Policy"] = "require-corp";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cache-Control"] = "no-cache";

            if (context.Request.RemoteEndPoint is not { } remote || !IPAddress.IsLoopback(remote.Address))
            {
                response.StatusCode = 403;
                return;
            }

            if (context.Request.HttpMethod is not ("GET" or "HEAD"))
            {
                response.StatusCode = 405;
                return;
            }

            var urlPath = context.Request.Url!.AbsolutePath;

            if (urlPath == "/" && basePath != "/")
            {
                response.Redirect(basePath);
                return;
            }

            if (!urlPath.StartsWith(basePath, StringComparison.Ordinal))
            {
                response.StatusCode = 404;
                return;
            }

            var name = Uri.UnescapeDataString(urlPath[basePath.Length..]);

            if (name.Length == 0)
                name = "index.html";

            SafeFilePath.ValidateRelative(name);

            // Only filesystem-discovered values reach file APIs. Request data is
            // a lookup key, never a component of a filesystem path.
            if (!files.TryGetValue(name, out var file))
            {
                response.StatusCode = 404;
                return;
            }

            // Recheck link ancestry in case the published tree changed after indexing.
            SafeFilePath.Resolve(root, file.RelativePath);
            var path = file.FullPath;

            if (!File.Exists(path))
            {
                response.StatusCode = 404;
                return;
            }

            response.ContentType = ContentType(path);
            using var stream = File.OpenRead(path);
            response.ContentLength64 = stream.Length;

            if (context.Request.HttpMethod == "GET")
                await stream.CopyToAsync(response.OutputStream, cancellationToken);
        }
        catch (InvalidDataException)
        {
            response.StatusCode = 400;
        }
        catch (UnauthorizedAccessException)
        {
            response.StatusCode = 403;
        }
        catch (IOException)
        {
            response.StatusCode = 500;
        }
        catch (Exception ex) when (ex is HttpListenerException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            response.Close();
        }
    }

    internal static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" or ".map" => "application/json",
        ".wasm" => "application/wasm",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".ico" => "image/x-icon",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        _ => "application/octet-stream"
    };
}
