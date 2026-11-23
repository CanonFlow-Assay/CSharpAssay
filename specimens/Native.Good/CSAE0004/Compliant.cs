using System.IO;

namespace Specimens.Core
{
    public static class Documents
    {
        public static bool HasContent(string content) => content.Length > 0;
    }
}

namespace Specimens.Core.Adapters
{
    public static class FileReader
    {
        public static string Read(string path) => File.ReadAllText(path);
    }
}
