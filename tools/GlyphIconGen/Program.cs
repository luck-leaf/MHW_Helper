// 把 MHW_Icons_SVG 的裁形 SVG（viewBox 0 0 64 64，<g matrix> 嵌套 + <path d style="fill:rgb()">）
// 栅格化成 96×96 透明底 PNG：WPF Geometry.Parse 解析路径、DrawingVisual 渲染。
// 用法：GlyphIconGen <svgDir> <outDir> [size]
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

if (args.Length < 2) { Console.Error.WriteLine("usage: GlyphIconGen <svgDir> <outDir> [size]"); return 1; }
var svgDir = args[0];
var outDir = args[1];
var size = args.Length > 2 ? int.Parse(args[2]) : 96;
Directory.CreateDirectory(outDir);

int ok = 0, fail = 0;
foreach (var file in Directory.GetFiles(svgDir, "*.svg").OrderBy(f => f, StringComparer.Ordinal))
{
    try
    {
        Render(Path.GetFileNameWithoutExtension(file) + ".png", file, outDir, size);
        ok++;
    }
    catch (Exception ex)
    {
        fail++;
        Console.WriteLine($"FAIL {Path.GetFileName(file)}: {ex.Message}");
    }
}
Console.WriteLine($"done ok={ok} fail={fail} size={size}");
return 0;

static void Render(string outName, string svgPath, string outDir, int size)
{
    var doc = XDocument.Load(svgPath);
    var svg = doc.Root!;
    // viewBox 0 0 64 64 → size
    double vbW = 64, vbH = 64;
    var vb = svg.Attribute("viewBox")?.Value;
    if (!string.IsNullOrEmpty(vb))
    {
        var parts = vb.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        if (parts.Length == 4) { vbW = parts[2]; vbH = parts[3]; }
    }
    var group = new DrawingGroup();
    using (var dc = group.Open())
    {
        var root = Matrix.Identity;
        Walk(svg, root, dc);
    }
    var scale = new ScaleTransform(size / vbW, size / vbH);
    var dv = new DrawingVisual();
    using (var dc = dv.RenderOpen())
    {
        dc.PushTransform(scale);
        dc.DrawDrawing(group);
        dc.Pop();
    }
    var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    rtb.Render(dv);
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(rtb));
    using var fs = File.Create(Path.Combine(outDir, outName));
    enc.Save(fs);
}

static void Walk(XElement el, Matrix parent, DrawingContext dc)
{
    var m = parent;
    var tr = el.Attribute("transform")?.Value;
    if (!string.IsNullOrEmpty(tr))
    {
        var local = ParseTransform(tr);
        m = Matrix.Multiply(parent, local);
    }
    if (el.Name.LocalName == "path")
    {
        var d = el.Attribute("d")?.Value;
        if (string.IsNullOrEmpty(d)) return;
        var style = ParseStyle(el.Attribute("style")?.Value);
        // 默认填充黑，fill-opacity 默认 1
        Color color = Colors.Black;
        double opacity = 1;
        if (style.TryGetValue("fill", out var f) && !string.IsNullOrEmpty(f))
        {
            if (f.StartsWith("#")) color = (Color)ColorConverter.ConvertFromString(f);
            else if (f.StartsWith("rgb"))
            {
                var nums = Regex.Matches(f, @"\d+").Select(x => int.Parse(x.Value)).ToArray();
                if (nums.Length >= 3) color = Color.FromRgb((byte)nums[0], (byte)nums[1], (byte)nums[2]);
            }
            else if (f != "none") color = (Color)ColorConverter.ConvertFromString(f);
        }
        if (style.TryGetValue("fill-opacity", out var fo)) opacity = double.Parse(fo, CultureInfo.InvariantCulture);
        if (opacity <= 0) return;
        var parsed = Geometry.Parse(d);
        var geo = parsed as PathGeometry ?? PathGeometry.CreateFromGeometry(parsed);
        geo.FillRule = FillRule.EvenOdd;
        var mt = new MatrixTransform(m);
        mt.Freeze();
        geo.Transform = mt;
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), color.R, color.G, color.B));
        brush.Freeze();
        dc.DrawGeometry(brush, null, geo);
        return;
    }
    foreach (var child in el.Elements())
    {
        if (child.Name.LocalName is "g" or "path" or "svg") Walk(child, m, dc);
    }
}

static Matrix ParseTransform(string tr)
{
    var m = Regex.Match(tr, @"matrix\(([^)]+)\)");
    if (m.Success)
    {
        var n = m.Groups[1].Value.Split(new[] { ',', ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        if (n.Length == 6) return new Matrix(n[0], n[1], n[2], n[3], n[4], n[5]);
    }
    return Matrix.Identity;
}

static Dictionary<string, string> ParseStyle(string s)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (string.IsNullOrEmpty(s)) return d;
    foreach (var part in s.Split(';'))
    {
        var kv = part.Split(':', 2);
        if (kv.Length == 2) d[kv[0].Trim()] = kv[1].Trim();
    }
    return d;
}