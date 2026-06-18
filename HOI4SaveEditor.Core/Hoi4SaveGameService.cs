namespace HOI4SaveEditor.Core;

public sealed class Hoi4SaveGameService
{
    private readonly Hoi4SaveParser _parser = new();
    private readonly Hoi4SaveWriter _writer = new();

    public Hoi4SaveGame Load(string path, IProgress<Hoi4LoadProgress>? progress = null) => _parser.Load(path, progress);

    public void Save(Hoi4SaveGame saveGame, string outputPath) => _writer.Save(saveGame, outputPath);
}

public sealed record Hoi4LoadProgress(int Percent, string Message, bool IsIndeterminate = false);
