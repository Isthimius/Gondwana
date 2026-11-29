using System.Drawing.Imaging;
using System.Reflection;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

// Run once per theme in a fresh process: dotnet run --project Testing/Gondwana.Tooling.ThemeProbe -- Light <output-directory>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var theme = Enum.Parse<ToolingTheme>(args[0]);
        var output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        var settings = Path.Combine(output, "preferences-" + theme + "-" + Guid.NewGuid());
        var workspace = Path.Combine(output, "sample-workspace");
        Directory.CreateDirectory(workspace);
        Environment.CurrentDirectory = workspace;
        AppContext.SetData("Gondwana.Tooling.SettingsRoot", settings);
        new ThemePreferenceStore(settings).Write(theme);
        // Probe-only opt-in; production apps retain SystemAware pending mixed-monitor validation.
        Application.SetHighDpiMode(args.Contains("--per-monitor-v2") ? HighDpiMode.PerMonitorV2 : HighDpiMode.SystemAware);
        ApplicationConfiguration.Initialize();
        Run(theme, output, args.Contains("--inspect"));
    }

    // Separate method ensures the preference is written before the process-wide appearance initializes.
    private static void Run(ToolingTheme theme, string output, bool inspect)
    {
        if (ToolingAppearance.Current != theme) throw new InvalidOperationException("Preference not restored.");
        ToolingAppearance.Initialize();
        // Reproduce the original code-first Studio strip independently of the new sizing owner.
        using (var baseline = new Form { ShowInTaskbar = false, Opacity = 0 })
        using (var native = new ToolStrip { ImageScalingSize = new Size(24, 24) })
        {
            var button = new ToolStripButton { AutoSize = false, Size = new Size(48, 48) };
            native.Items.Add(button);
            baseline.Controls.Add(native);
            baseline.Show();
            Application.DoEvents();
            Console.WriteLine($"Native startup baseline: awareness={Application.HighDpiMode}, DPI={native.DeviceDpi}, AutoScaleMode={baseline.AutoScaleMode}, AutoScaleDimensions={baseline.AutoScaleDimensions}, button={button.Size}, ImageScalingSize={native.ImageScalingSize}");
        }
        foreach (var app in new[] { "Studio", "Assets", "Tilesheets", "Animations", "Audio", "Scenes", "Sprites" })
        {
            var assembly = Assembly.Load(app == "Studio" ? "Gondwana.Tooling.Studio.WinForms" : $"Gondwana.Tooling.Studio.{app}.WinForms");
            // Audio retains its historical MainForm namespace; resolve the shell by type rather than guessing it.
            var type = assembly.GetTypes().Single(t => t.Name == "MainForm" && typeof(Form).IsAssignableFrom(t));
            using var form = (Form)Activator.CreateInstance(type, nonPublic: true)!;
            form.Show();
            Application.DoEvents();
            if (app == "Studio")
            {
                var create = type.GetMethod("NewDocument", BindingFlags.Instance | BindingFlags.NonPublic)!;
                foreach (var format in new[] { "gaf", "gts", "gani", "gsnd", "gscn", "gspr" })
                {
                    var arguments = create.GetParameters().Select(p => p.DefaultValue).ToArray();
                    arguments[0] = format;
                    arguments[1] = format == "gaf" ? Path.Combine(output, theme + ".gaf") : null;
                    create.Invoke(form, arguments);
                }
            }
            else
            {
                if (app == "Assets")
                    type.GetMethod("OpenDocument", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                        .Invoke(form, new object?[] { Path.Combine(output, theme + ".gaf") });
                else
                {
                    var create = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                        .First(m => m.Name == "NewDocument" && m.GetParameters().All(p => p.IsOptional));
                    create.Invoke(form, create.GetParameters().Select(p => p.DefaultValue).ToArray());
                }
            }
            ToolingAppearance.Apply(form);
            Application.DoEvents();
            if (app == "Studio") type.GetMethod("RebuildViewMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
            var view = form.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&View");
            var themeMenu = view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Theme");
            if (!themeMenu.DropDownItems.Cast<ToolStripMenuItem>().Select(item => item.Text)
                .SequenceEqual(new[] { "Dark", "Dark Blue", "Light" }) ||
                themeMenu.DropDownItems.Cast<ToolStripMenuItem>().Single(item => item.Checked).Text != ToolingPalette.Name(theme))
                throw new InvalidOperationException($"{app}: incorrect theme menu");
            var outerDock = Descendants(form).OfType<DockPanel>().First();

            foreach (var dock in Descendants(form).OfType<DockPanel>().ToArray())
            {
                using var expectedTheme = ReferenceEquals(dock, outerDock)
                    ? ToolingAppearance.CreateDocumentHostTheme(theme)
                    : ToolingAppearance.CreateDockTheme(theme);

                if (dock.Theme.GetType() != expectedTheme.GetType())
                    throw new InvalidOperationException($"{app}: mismatched docking theme");

                if (!dock.Theme.Skin.DockPaneStripSkin.TextFont.Equals(expectedTheme.Skin.DockPaneStripSkin.TextFont))
                    throw new InvalidOperationException($"{app}: incorrect native docking tab font");

                if (dock.Theme.Extender.DockPaneStripFactory.GetType() != expectedTheme.Extender.DockPaneStripFactory.GetType())
                    throw new InvalidOperationException($"{app}: incorrect outer or nested docking tab factory");

                bool isOuter = ReferenceEquals(dock, outerDock);
                Console.WriteLine($"Tabs {app}: outer={isOuter}, factory={dock.Theme.Extender.DockPaneStripFactory.GetType().Name}");

                foreach (var pane in dock.Panes.Cast<DockPane>().Where(pane => pane.Appearance == DockPane.AppearanceStyle.Document))
                {
                    var tabs = pane.TabStripControl;
                    Console.WriteLine($"Document strip {app}: outer={isOuter}, height={tabs.Height}px");

                    if (isOuter && pane.Visible && tabs.Visible && tabs.Height != DocumentTabSizing.ForDpi(tabs.DeviceDpi).TabHeight)
                        throw new InvalidOperationException($"{app}: incorrect outer document tab height");
                }

                foreach (var content in dock.Contents.OfType<DockContent>().ToArray()) content.Activate();
            }
            foreach (var grid in Descendants(form).OfType<PropertyGrid>())
                if (grid.ViewBackColor != ToolingAppearance.Palette.Background ||
                    grid.SelectedItemWithFocusBackColor != ToolingAppearance.Palette.Selection)
                    throw new InvalidOperationException($"{app}: unstyled nested property grid");
            foreach (var tree in Descendants(form).OfType<TreeView>())
                if (tree.BackColor != ToolingAppearance.Palette.Background)
                    throw new InvalidOperationException($"{app}: unstyled nested tree");
            var outer = Descendants(form).OfType<DockPanel>().First();
            var floating = outer.Contents.OfType<DockContent>().First();
            var state = floating.DockState;
            floating.DockState = DockState.Float;
            Application.DoEvents();
            floating.DockState = state;
            Application.DoEvents();
            foreach (var strip in Descendants(form).OfType<DpiToolStrip>())
            {
                bool isStudioToolbar = app == "Studio" && strip.Name == "StudioToolbar";
                bool isPaneToolbar = strip is PaneToolStrip || strip.Name is "GtsImageToolbar" or "GtsRegionToolbar";
                int buttonLogical = isStudioToolbar ? 48 : isPaneToolbar ? 28 : 32;
                int imageLogical = isStudioToolbar ? 32 : isPaneToolbar ? 16 : 24;
                int buttonPixels = ToolbarSizing.Pixels(buttonLogical, strip.DeviceDpi);
                int imagePixels = ToolbarSizing.Pixels(imageLogical, strip.DeviceDpi);
                if (strip.ImageScalingSize != new Size(imagePixels, imagePixels))
                    throw new InvalidOperationException("Incorrect image scaling size.");
                foreach (var item in strip.Items.Cast<ToolStripItem>().Where(item => item.Image is not null))
                {
                    int width = item.DisplayStyle == ToolStripItemDisplayStyle.ImageAndText
                        ? Math.Max(buttonPixels, item.GetPreferredSize(Size.Empty).Width)
                        : buttonPixels;

                    if (item.Size != new Size(width, buttonPixels) || item.Image!.Size != new Size(imagePixels, imagePixels))
                        throw new InvalidOperationException($"{app}/{item.Name}: incorrect DPI metrics.");

                    Console.WriteLine($"DPI {app}/{item.Name}: awareness={Application.HighDpiMode}, DeviceDpi={strip.DeviceDpi}, bounds={item.Bounds}, image={item.Image.Size}");
                }
            }
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            using (var graphics = Graphics.FromImage(bitmap)) RenderDock(outer, graphics, form.Location);
            bitmap.Save(Path.Combine(output, $"{theme}-{app}.png"), ImageFormat.Png);
            Console.WriteLine($"PASS {theme} {app}: startup, menus, nested controls/docks, activation, float/redock, capture, dispose");
            if (inspect && app == "Studio")
            {
                form.Text += " — " + ToolingPalette.Name(theme) + " validation";
                using var timer = new System.Windows.Forms.Timer { Interval = 180000 };
                timer.Tick += (_, _) => form.Dispose();
                timer.Start();
                Application.Run(form);
                return;
            }
        }
    }

    // DockPanel dummy surfaces obscure panes in DrawToBitmap. Render each visible pane and its active
    // content explicitly, then its nested workspace. These are control renderings, not desktop screenshots.
    private static void RenderDock(DockPanel dock, Graphics graphics, Point origin)
    {
        void Draw(Control control)
        {
            if (control.Width <= 0 || control.Height <= 0) return;
            using var image = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(image, new Rectangle(Point.Empty, control.Size));
            var point = control.PointToScreen(Point.Empty);
            graphics.DrawImageUnscaled(image, point.X - origin.X, point.Y - origin.Y);
        }
        foreach (var pane in dock.Panes.Where(pane => !pane.IsHidden))
        {
            Draw(pane);
            if (pane.ActiveContent is not Control content) continue;
            Draw(content);
            foreach (var inner in Descendants(content).OfType<DockPanel>()) RenderDock(inner, graphics, origin);
        }
    }
    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (Control child in control.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
