namespace Gondwana.Games.MazeChase;

internal interface IScoreStore
{
    string? Read();
    void Write(string json);
}

internal sealed class FileScores : IScoreStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gondwana", "MazeChase", "scores.json");

    public string? Read() => File.Exists(_path) ? File.ReadAllText(_path) : null;

    public void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N");

        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
