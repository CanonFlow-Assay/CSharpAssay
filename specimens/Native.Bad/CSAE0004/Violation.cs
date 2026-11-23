using System.IO;

namespace Specimens.Core;

public static class CoreFile
{
    public static string Read(string path) => File.ReadAllText(path);
}
