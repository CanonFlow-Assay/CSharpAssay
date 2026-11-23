using System.IO;

namespace Specimens.Core;

#pragma warning disable CSAE0004
public static class CoreFile
{
    public static string Read(string path) => File.ReadAllText(path);
}
#pragma warning restore CSAE0004
