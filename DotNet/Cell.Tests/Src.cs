using System;
using System.IO;
using System.Linq;

namespace Cell.Tests
{
    /// <summary>Locates the Cell.Sim source tree for static tests.</summary>
    public static class Src
    {
        public static string SimDir
        {
            get
            {
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Cell.Sim"))) d = d.Parent;
                if (d == null) throw new DirectoryNotFoundException("Cell.Sim sources not found above " + AppContext.BaseDirectory);
                return Path.Combine(d.FullName, "Cell.Sim");
            }
        }
        public static string[] SimFiles => Directory.GetFiles(SimDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .OrderBy(f => f, StringComparer.Ordinal).ToArray();
        public static string Rel(string f) => f.Substring(SimDir.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
    }
}
