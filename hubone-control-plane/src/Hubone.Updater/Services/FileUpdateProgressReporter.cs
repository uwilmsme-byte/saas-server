using System.Text.Json;
using Hubone.Shared.Dto;
using Hubone.Updater.Options;

namespace Hubone.Updater.Services;

public sealed class FileUpdateProgressReporter : IUpdateProgressReporter
{
    private readonly string _path;

    public FileUpdateProgressReporter(UpdaterOptions options) => _path = options.ProgressHandoffFilePath;

    public void Report(UpdateProgressState state)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(state);
        var tmpPath = _path + ".tmp";
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, _path, overwrite: true);
    }
}
