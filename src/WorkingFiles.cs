using System;
using System.Collections.Generic;
using System.IO;

namespace SRLogbook
{
    /// <summary>One source of truth for browsing, opening, creating and selecting work for upload.</summary>
    internal static class WorkingFiles
    {
        internal static string Folder(string appDir, string selected)
        {
            string managed = AppPaths.PersonalProgress(appDir);
            string standard = AppPaths.MatLocal(appDir);
            if (string.IsNullOrWhiteSpace(selected)) return standard;
            if (!Path.IsPathRooted(selected) || selected.StartsWith(@"\\", StringComparison.Ordinal)
                || selected.Length < 3 || selected[1] != ':' || (selected[2] != '\\' && selected[2] != '/'))
                throw new InvalidDataException("Choose a local working folder.");
            string full = Path.GetFullPath(selected).TrimEnd('\\', '/');
            // Older builds stored PersonalWorkspaceSRRec itself as the default. Never scan its
            // Reference, Public_Temp or manifest children when the working folder is empty.
            if (full.Equals(managed, StringComparison.OrdinalIgnoreCase)) return standard;
            if (full.Length <= 2 || SyncData.IsWithin(appDir, full) ||
                (SyncData.IsWithin(full, appDir) && !SyncData.IsWithin(full, standard)))
                throw new InvalidDataException("Choose a dedicated working folder, not application data.");
            FileTransfers.NoLinks(full);
            return full;
        }

        internal static string Read(string appDir)
        {
            string config = Path.Combine(appDir, "progress.json");
            if (!File.Exists(config)) return Folder(appDir, null);
            var d = SyncData.Serializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(config));
            if (d == null || !d.ContainsKey("folder") || !(d["folder"] is string))
                throw new InvalidDataException("Invalid progress folder configuration.");
            return Folder(appDir, (string)d["folder"]);
        }

        internal static string Select(string appDir, string selected)
        {
            string folder = Folder(appDir, selected);
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
            SyncData.WriteAtomic(Path.Combine(appDir, "progress.json"), SyncData.Serializer().Serialize(new { folder = folder }));
            return folder;
        }

        // Skip Office lock files, transient downloads, backups, hidden files and internal folders.
        // No automatic fallback to the app directory, the temp area or a parent directory.
        internal static bool InternalFile(string name)
        {
            return name.StartsWith("~$", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(".", StringComparison.Ordinal)
                || name.IndexOf(".tmp-", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf(".dl-", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf(".bak-", StringComparison.OrdinalIgnoreCase) >= 0
                || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
                || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Visible(FileSystemInfo item)
        {
            return !InternalFile(item.Name) &&
                (item.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0;
        }

        internal static List<string> Files(string folder, bool uploads)
        {
            FileTransfers.NoLinks(folder);
            List<string> result = new List<string>();
            Stack<DirectoryInfo> pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(folder));
            while (pending.Count > 0)
            {
                DirectoryInfo current = pending.Pop();
                foreach (FileSystemInfo item in current.EnumerateFileSystemInfos())
                {
                    if (!Visible(item)) continue;
                    DirectoryInfo child = item as DirectoryInfo;
                    if (child != null) { pending.Push(child); continue; }
                    if (uploads && ((FileInfo)item).Length > FileTransfers.MaxUploadBytes) continue;
                    result.Add(item.FullName);
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        internal static string Size(long length)
        {
            if (length < 1024) return length + " B";
            if (length < 1024 * 1024) return (length / 1024d).ToString("0.#") + " KB";
            return (length / (1024d * 1024d)).ToString("0.#") + " MB";
        }
    }
}
