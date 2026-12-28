using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// poedb 数据挖掘器：抓取 -> 缓存 -> 解析为 JSON
// 用法: dotnet run -- fetch   下载全部页面到 _cache/poedb
//       dotnet run -- parse   解析为 src/MhwSave.Core/Data/*.json

string mode = args.Length > 0 ? args[0] : "fetch";
string root = AppContext.BaseDirectory;
// 向上找到 MhwSaveTool 根
var dir = new DirectoryInfo(root);
while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MhwSave.slnx")) && !File.Exists(Path.Combine(dir.FullName, "MhwSave.sln"))) dir = dir.Parent;
if (dir == null) { Console.WriteLine("找不到解决方案根"); return; }
string repo = dir.FullName;

if (mode == "weapondetail") { WeaponDetailParse.Run(repo); return; }
if (mode == "craftmerge") { CraftMerge.Run(repo); return; }

string cache = Path.Combine(repo, "_cache", "poedb");
Directory.CreateDirectory(cache);

const string Base = "https://mhw.poedb.tw/chs/";
var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
{
    Timeout = TimeSpan.FromSeconds(60)
};
http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
http.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate");

string[] weaponTypes = { "w_sword", "tachi", "sword", "c_axe", "s_axe", "l_sword", "hammer", "whistle", "lance", "g_lance", "rod", "lbg", "hbg", "bow" };

if (mode == "fetch")
{
    var jobs = new List<(string path, string file)>();

    // 1. 稀有度页（防具套装目录）
    for (int r = 1; r <= 12; r++) jobs.Add(($"armors/{r}", $"armors_{r:D2}.html"));
    // 2. 基础列表
    foreach (var p in new[] { "skills", "charms", "locations", "monsters/large", "monsters/small", "monsters/guiding_lands", "decorations" })
        jobs.Add((p, p.Replace('/', '_') + ".html"));
    // 3. 武器 14 类 × 12 稀有度
    foreach (var t in weaponTypes)
        for (int r = 1; r <= 12; r++) jobs.Add(($"weapons/{t}/{r}", $"w_{t}_{r:D2}.html"));

    Console.WriteLine($"基础页 {jobs.Count} 个，开始下载…");
    var setIds = new HashSet<int>();
    await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (j, ct) =>
    {
        var html = await GetAsync(Base + j.path);
        if (html == null) { Console.WriteLine($"  ✗ {j.path}"); return; }
        File.WriteAllText(Path.Combine(cache, j.file), html, Encoding.UTF8);
    });
    // 从稀有度页提取套装 id
    for (int r = 1; r <= 12; r++)
    {
        var f = Path.Combine(cache, $"armors_{r:D2}.html");
        if (!File.Exists(f)) continue;
        foreach (Match m in Regex.Matches(File.ReadAllText(f), @"/chs/armorset/(\d+)/"))
            setIds.Add(int.Parse(m.Groups[1].Value));
    }
    Console.WriteLine($"套装 = {setIds.Count}，开始下载套装详情…");

    int ok = 0, fail = 0;
    await Parallel.ForEachAsync(setIds, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (id, ct) =>
    {
        var file = Path.Combine(cache, $"set_{id}.html");
        if (File.Exists(file) && new FileInfo(file).Length > 2000) { Interlocked.Increment(ref ok); return; }
        var html = await GetAsync($"{Base}armorset/{id}/x");
        if (html == null) { Interlocked.Increment(ref fail); return; }
        File.WriteAllText(file, html, Encoding.UTF8);
        Interlocked.Increment(ref ok);
    });
    Console.WriteLine($"套装详情 ok={ok} fail={fail}");

    // 怪物 / 地区 详情（href 需正确 slug）
    var details = new List<(string url, string file)>();
    foreach (var list in new[] { "monsters_large.html", "monsters_small.html", "monsters_guiding_lands.html" })
    {
        var p = Path.Combine(cache, list);
        if (!File.Exists(p)) continue;
        foreach (Match m in Regex.Matches(File.ReadAllText(p), @"href='(/chs/monster/\d+/[^']+)'"))
            details.Add((m.Groups[1].Value, "mon_" + Regex.Match(m.Groups[1].Value, @"monster/(\d+)/").Groups[1].Value + ".html"));
    }
    var lp = Path.Combine(cache, "locations.html");
    if (File.Exists(lp))
        foreach (Match m in Regex.Matches(File.ReadAllText(lp), @"href='(/chs/location/\d+/[^']+)'"))
            details.Add((m.Groups[1].Value, "loc_" + Regex.Match(m.Groups[1].Value, @"location/(\d+)/").Groups[1].Value + ".html"));

    details = details.GroupBy(d => d.file).Select(g => g.First()).ToList();
    Console.WriteLine($"怪物/地区详情 = {details.Count}，开始下载…");
    ok = 0; fail = 0;
    await Parallel.ForEachAsync(details, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (d, ct) =>
    {
        var file = Path.Combine(cache, d.file);
        if (File.Exists(file) && new FileInfo(file).Length > 2000) { Interlocked.Increment(ref ok); return; }
        var html = await GetAsync("https://mhw.poedb.tw" + d.url);
        if (html == null) { Interlocked.Increment(ref fail); return; }
        File.WriteAllText(file, html, Encoding.UTF8);
        Interlocked.Increment(ref ok);
    });
    Console.WriteLine($"详情 ok={ok} fail={fail}");
    Console.WriteLine($"缓存目录: {cache}");
}
else if (mode == "parse")
{
    DataParser.Run(cache, Path.Combine(repo, "src", "MhwSave.Core", "Data"));
}

async Task<string?> GetAsync(string url)
{
    for (int attempt = 0; attempt < 3; attempt++)
    {
        try
        {
            using var resp = await http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length < 1000) return null;
            return Encoding.UTF8.GetString(bytes);
        }
        catch { await Task.Delay(400 * (attempt + 1)); }
    }
    return null;
}
