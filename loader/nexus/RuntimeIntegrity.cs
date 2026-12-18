using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace LineLoader {
    // Verify the private runtime only. Mods and the game have separate checks.
    internal static class RuntimeIntegrity {
        private static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;

        private static Dictionary<string,string> ReadManifest() {
            var files = new Dictionary<string,string>(CI);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RuntimeHashes")) {
                if (stream == null) throw new InvalidDataException("Missing embedded file list.");
                using (var reader = new StreamReader(stream, Encoding.ASCII)) {
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        if (line.Length <= 66 || line.Substring(64,2) != "  ")
                            throw new InvalidDataException("Invalid embedded file list.");
                        files.Add(line.Substring(66), line.Substring(0,64));
                    }
                }
            }
            if (files.Count != 579 || !files.ContainsKey("Python/python.exe") ||
                !files.ContainsKey("Tools/overlay_merge.py"))
                throw new InvalidDataException("Incomplete embedded file list.");
            return files;
        }

        private static void CheckDirectory(string directory, string prefix, HashSet<string> dirs,
                                           Dictionary<string,string> files, SHA256 sha) {
            // Check before enumerating each directory. Never descend through a junction.
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked folder in SOTL Loader/" + prefix);
            foreach (var path in Directory.EnumerateFileSystemEntries(directory)) {
                string rel = prefix + Path.GetFileName(path);
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked path in SOTL Loader/" + rel);
                if ((attributes & FileAttributes.Directory) != 0) {
                    if (!dirs.Remove(rel)) throw new InvalidDataException("Unexpected folder in SOTL Loader/" + rel);
                    CheckDirectory(path, rel + "/", dirs, files, sha);
                    continue;
                }
                string expected;
                if (!files.TryGetValue(rel, out expected))
                    throw new InvalidDataException("Unexpected file in SOTL Loader/" + rel);
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                    string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                    if (!CI.Equals(expected, actual))
                        throw new InvalidDataException("Changed file in SOTL Loader/" + rel);
                }
                files.Remove(rel);
            }
        }

        internal static void Verify() {
            try {
                var files = ReadManifest();
                var dirs = new HashSet<string>(CI);
                foreach (string name in files.Keys)
                    for (int i = name.IndexOf('/'); i >= 0; i = name.IndexOf('/', i + 1))
                        dirs.Add(name.Substring(0, i));
                using (var sha = SHA256.Create())
                    CheckDirectory(Service.Tools, "", dirs, files, sha);
                foreach (string missing in files.Keys)
                    throw new InvalidDataException("Missing file in SOTL Loader/" + missing);
            } catch (Exception e) {
                throw new InvalidDataException("Loader integrity check failed.\r\n" + e.Message +
                    "\r\n\r\nClose the loader. Move the old SOTL Loader folder aside and extract the entire trusted release ZIP again. Keep your mods and backups.", e);
            }
        }
    }
}
