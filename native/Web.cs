// 링크 제목 가져오기
using System.Text;
using System.Text.RegularExpressions;

namespace Seorap;

public static class Web
{
    public static async Task FillTitle(Link l)
    {
        try
        {
            using var cts = new CancellationTokenSource(8000);
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, l.Url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            using var res = await Ai.Http.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, cts.Token);
            using var s = await res.Content.ReadAsStreamAsync(cts.Token);
            var buf = new byte[256 * 1024];
            int got = 0, n;
            while (got < buf.Length && (n = await s.ReadAsync(buf.AsMemory(got), cts.Token)) > 0) got += n;
            var html = Encoding.UTF8.GetString(buf, 0, got);
            var m = Regex.Match(html, @"<title[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase);
            if (!m.Success) return;
            var t = System.Net.WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim());
            if (t.Length > 0 && l.Title.Length == 0) { l.Title = t.Truncate(120); Store.Updated(l); }
        }
        catch { }
    }
}
