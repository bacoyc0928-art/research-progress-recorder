using System;
using System.Collections.Generic;
using System.IO;

namespace SRLogbook
{
    public class PostItem
    {
        public string Id { get; set; }
        public string Author { get; set; }
        public string Time { get; set; }
        public string Body { get; set; }
    }

    /// <summary>快速发行：帖子以 posts/&lt;时间-账号-随机&gt;.txt 存放，已阅状态存 posts/read/&lt;账号&gt;.json。</summary>
    public static class Posts
    {
        public const string Dir = "posts";

        public static string ReadPath(string login) { return Dir + "/read/" + login + ".json"; }

        public static PostItem ParseId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length < 20 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string ts = id.Substring(0, 14);
            for (int i = 0; i < ts.Length; i++) if (!char.IsDigit(ts[i])) return null;
            if (id.Length < 16 || id[14] != '-') return null;
            string rest = id.Substring(15);
            int dash = rest.LastIndexOf('-');
            if (dash <= 0) return null;
            PostItem p = new PostItem();
            p.Id = id;
            p.Author = rest.Substring(0, dash);
            DateTime stamp;
            if (!DateTime.TryParseExact(ts, "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out stamp)) return null;
            p.Time = stamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            return p;
        }

        // Badge polling needs IDs, not every post body on each 90-second tick.
        public static List<PostItem> ListHeaders(string owner, string repo, string branch, string token)
        {
            List<PostItem> list = new List<PostItem>();
            Dictionary<string, string> files = GitHubSync.ListFileShas(owner, repo, Dir, branch, token);
            foreach (KeyValuePair<string, string> kv in files)
            {
                if (!kv.Key.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
                PostItem p = ParseId(kv.Key.Substring(0, kv.Key.Length - 4));
                if (p == null) continue;
                list.Add(p);
            }
            list.Sort(delegate(PostItem a, PostItem b) { return string.CompareOrdinal(b.Id, a.Id); });
            return list;
        }

        public static List<PostItem> List(string owner, string repo, string branch, string token)
        {
            return ListSelected(owner, repo, branch, token, null, false);
        }

        public static List<PostItem> ListSelected(string owner, string repo, string branch, string token, ICollection<string> seen, bool history)
        {
            var result = new List<PostItem>();
            foreach (var post in ListHeaders(owner, repo, branch, token))
            {
                if (seen != null && seen.Contains(post.Id) != history) continue;
                string sha;
                post.Body = GitHubSync.GetFile(owner, repo, Dir + "/" + post.Id + ".txt", branch, token, out sha);
                if (post.Body != null) result.Add(post); // Deleted after listing; do not create a phantom empty post.
            }
            return result;
        }

        public static string Publish(string owner, string repo, string branch, string token, string login, string body)
        {
            string id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + login + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            GitHubSync.PutFile(owner, repo, Dir + "/" + id + ".txt", branch, token, body, null);
            return id;
        }

        public static List<string> ReadIds(string owner, string repo, string branch, string token, string login)
        {
            string sha = null;
            string json = GitHubSync.GetFile(owner, repo, ReadPath(login), branch, token, out sha);
            return ParseReadIds(json);
        }

        private static List<string> ParseReadIds(string json)
        {
            if (json == null) return new List<string>();
            if (!json.TrimStart().StartsWith("[", StringComparison.Ordinal)) throw new InvalidDataException("Invalid read history.");
            var ids = SyncData.Serializer().Deserialize<List<string>>(json);
            if (ids == null) throw new InvalidDataException("Invalid read history.");
            return ids;
        }

        public static void MarkRead(string owner, string repo, string branch, string token, string login, string id)
        {
            for (int attempt = 0; ; attempt++)
            {
                string sha = null;
                string json = GitHubSync.GetFile(owner, repo, ReadPath(login), branch, token, out sha);
                List<string> ids = ParseReadIds(json);
                if (ids.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase))) return;
                ids.Add(id);
                if (ids.Count > 2000) ids.RemoveRange(0, ids.Count - 2000);
                string body = SyncData.Serializer().Serialize(ids);
                try { GitHubSync.PutFile(owner, repo, ReadPath(login), branch, token, body, sha); return; }
                catch (GitHubApiException ex) { if (attempt >= 2 || (ex.StatusCode != 409 && ex.StatusCode != 422)) throw; }
            }
        }

        public static void Delete(string owner, string repo, string branch, string token, string id)
        {
            var post = ParseId(id);
            if (post == null || !string.Equals(post.Author, GitHubSync.GetUserLogin(token), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only the author can delete a post.");
            string path = Dir + "/" + id + ".txt";
            Dictionary<string, string> map = GitHubSync.ListFileShas(owner, repo, Dir, branch, token);
            string sha;
            if (!map.TryGetValue(id + ".txt", out sha)) throw new InvalidDataException("帖子不存在或已被删除。");
            GitHubSync.DeleteFile(owner, repo, path, branch, token, sha);
        }
    }
}
