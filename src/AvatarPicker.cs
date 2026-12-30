// 帳號頭像擷取：先把網頁畫面定格成截圖，再讓使用者在截圖上選。
// 好處：不用在網頁上點擊（很多站一按頭像就彈選單），也不依賴各家網站的版面。
// 腳本只回傳「可能是頭像的方框座標」，不回傳文字、網址或任何帳號資料。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace EggSplitShell;

internal static class AvatarCapture
{
    private const int OutputSize = 256;

    private const string FindScript = @"
(() => {
  const found = [];
  const visit = (root) => {
    for (const el of root.querySelectorAll('*')) {
      if (el.shadowRoot) visit(el.shadowRoot);
      const r = el.getBoundingClientRect();
      if (r.width < 20 || r.height < 20 || r.width > 120 || r.height > 120) continue;
      const ratio = r.width / r.height;
      if (ratio < 0.85 || ratio > 1.18) continue;
      const cx = r.x + r.width / 2, cy = r.y + r.height / 2;
      if (cx < 0 || cy < 0 || cx > innerWidth || cy > innerHeight) continue;
      const style = getComputedStyle(el);
      if (style.visibility === 'hidden' || style.opacity === '0') continue;
      const tag = el.tagName.toLowerCase();
      const radius = parseFloat(style.borderTopLeftRadius) || 0;
      const round = style.borderTopLeftRadius.endsWith('%') ? radius >= 40 : radius >= r.width * 0.4;
      const picture = tag === 'img' || tag === 'svg' || style.backgroundImage.startsWith('url(');
      if (!picture && !round) continue;
      const top = el.getRootNode().elementFromPoint(cx, cy);
      if (top && !el.contains(top) && !top.contains(el)) continue;
      let meta = '', node = el;
      for (let i = 0; i < 4 && node; i++, node = node.parentElement) {
        for (const a of ['alt', 'class', 'id', 'aria-label', 'data-testid', 'src'])
          meta += ' ' + (node.getAttribute(a) || '');
      }
      meta = meta.toLowerCase();
      let s = 0;
      if (/avatar|profile|account|user|帳戶|帳號/.test(meta)) s += 50;
      if (/googleusercontent\.com\/a|gravatar|graph\.microsoft/.test(meta)) s += 60;
      if (/logo|favicon|emoji|sprite/.test(meta)) s -= 40;
      if (round) s += 25;
      if (picture && tag !== 'svg') s += 10;
      if ((r.left < 340 && r.bottom > innerHeight - 110) ||
          (r.right > innerWidth - 140 && r.top < 110)) s += 25;
      found.push({ x: r.x, y: r.y, w: r.width, h: r.height, s });
    }
  };
  visit(document);
  found.sort((a, b) => b.s - a.s || b.w - a.w);
  const items = [];
  for (const c of found) {
    const dup = items.some(k => Math.abs(k.x + k.w / 2 - c.x - c.w / 2) < 20 &&
                                Math.abs(k.y + k.h / 2 - c.y - c.h / 2) < 20);
    if (!dup && c.s > 0) items.push(c);
    if (items.length >= 8) break;
  }
  return { vw: innerWidth, sx: scrollX, sy: scrollY, items };
})()";

    private sealed record PageInfo(double Width, double ScrollX, double ScrollY,
        List<Rectangle> Boxes, bool Confident);

    /// <summary>截圖 → 選取 → 存成 savePath。使用者取消回傳 false，失敗丟例外。</summary>
    public static async Task<bool> RunAsync(IWin32Window? owner, CoreWebView2 core,
        string name, string savePath)
    {
        using var shot = await ScreenshotAsync(core);
        var page = await FindAsync(core, shot.Width);

        Rectangle selection;
        using (var dialog = new AvatarPickerForm(name, shot, page.Boxes, page.Confident,
                   (int)Math.Round(48 * shot.Width / page.Width)))
        {
            if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
            selection = dialog.Selection;
        }

        using var cropped = Crop(shot, selection, OutputSize);
        using var sharp = await TrySharpAsync(core, page, shot.Width, selection);
        var result = sharp != null && LooksSame(cropped, sharp) ? sharp : cropped;
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        result.Save(savePath, ImageFormat.Png);
        return true;
    }

    private static async Task<Bitmap> ScreenshotAsync(CoreWebView2 core)
    {
        using var stream = new MemoryStream();
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
        stream.Position = 0;
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    // 自動框選只是輔助：任何失敗都退回手動框選。
    private static async Task<PageInfo> FindAsync(CoreWebView2 core, int shotWidth)
    {
        var boxes = new List<Rectangle>();
        try
        {
            using var doc = JsonDocument.Parse(await core.ExecuteScriptAsync(FindScript));
            var root = doc.RootElement;
            double width = root.GetProperty("vw").GetDouble();
            double scale = shotWidth / width;
            double best = 0;
            foreach (var item in root.GetProperty("items").EnumerateArray())
            {
                if (boxes.Count == 0) best = item.GetProperty("s").GetDouble();
                int Px(string key) => (int)Math.Round(item.GetProperty(key).GetDouble() * scale);
                boxes.Add(new Rectangle(Px("x"), Px("y"), Px("w"), Px("h")));
            }
            return new PageInfo(width, root.GetProperty("sx").GetDouble(),
                root.GetProperty("sy").GetDouble(), boxes, best >= 70);
        }
        catch
        {
            return new PageInfo(shotWidth, 0, 0, boxes, false);
        }
    }

    // 小頭像直接放大會糊，請瀏覽器把選取區域以較高倍率重畫一次。
    private static async Task<Bitmap?> TrySharpAsync(CoreWebView2 core, PageInfo page,
        int shotWidth, Rectangle sel)
    {
        try
        {
            double toCss = page.Width / shotWidth;
            string args = JsonSerializer.Serialize(new
            {
                format = "png",
                clip = new
                {
                    x = sel.X * toCss + page.ScrollX,
                    y = sel.Y * toCss + page.ScrollY,
                    width = sel.Width * toCss,
                    height = sel.Height * toCss,
                    scale = Math.Clamp(OutputSize / (sel.Width * toCss), 1.0, 8.0),
                },
            });
            string json = await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot", args);
            using var doc = JsonDocument.Parse(json);
            using var stream = new MemoryStream(
                Convert.FromBase64String(doc.RootElement.GetProperty("data").GetString()!));
            using var image = Image.FromStream(stream);
            return Crop(image, new Rectangle(0, 0, image.Width, image.Height), OutputSize);
        }
        catch
        {
            return null;
        }
    }

    public static Bitmap Crop(Image source, Rectangle area, int size)
    {
        var output = new Bitmap(size, size);
        using var g = Graphics.FromImage(output);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(source, new Rectangle(0, 0, size, size), area, GraphicsUnit.Pixel);
        return output;
    }

    // 防呆：高解析版若和使用者看到的選取內容差太多（座標偏掉），就不用它。
    private static bool LooksSame(Bitmap a, Bitmap b)
    {
        using var sa = Crop(a, new Rectangle(0, 0, a.Width, a.Height), 16);
        using var sb = Crop(b, new Rectangle(0, 0, b.Width, b.Height), 16);
        long diff = 0;
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                Color p = sa.GetPixel(x, y), q = sb.GetPixel(x, y);
                diff += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B);
            }
        return diff / (16 * 16 * 3) < 18;
    }
}

internal sealed class AvatarPickerForm : Form
{
    private sealed class Canvas : Panel
    {
        public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    private readonly Bitmap _shot;
    private readonly List<Rectangle> _boxes;
    private readonly int _defaultSize;
    private readonly Canvas _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(30, 30, 34) };
    private readonly Canvas _preview = new() { Width = 180, Height = 180 };
    private readonly Button _ok = new() { Text = "使用這個頭像", Width = 180, Height = 40, Enabled = false, DialogResult = DialogResult.OK };
    private Point? _dragStart;
    private bool _dragged;

    /// <summary>選取範圍（截圖像素座標，正方形）。</summary>
    public Rectangle Selection { get; private set; }

    public AvatarPickerForm(string name, Bitmap shot, List<Rectangle> boxes, bool preselect, int defaultSize)
    {
        _shot = shot;
        _boxes = boxes;
        _defaultSize = defaultSize;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"擷取「{name}」的帳號頭像";
        ClientSize = new Size(1100, 700);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Microsoft JhengHei UI", 10f);

        var side = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 210,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12),
        };
        var hint = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(184, 0),
            Text = "點橘色框，或在頭像上拖拉框選。\n滾輪可微調大小，方向鍵可微調位置。\n\n" +
                   "畫面上看不到頭像？先按取消，在網頁上打開帳號選單或側欄，再擷取一次。",
        };
        var cancel = new Button { Text = "取消", Width = 180, Height = 34, DialogResult = DialogResult.Cancel };
        side.Controls.Add(_preview);
        side.Controls.Add(_ok);
        side.Controls.Add(cancel);
        side.Controls.Add(hint);

        Controls.Add(_canvas);
        Controls.Add(side);
        AcceptButton = _ok;
        CancelButton = cancel;
        ResumeLayout(false);
        PerformLayout();

        _canvas.Paint += PaintCanvas;
        _preview.Paint += PaintPreview;
        _canvas.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _canvas.Focus();
            _dragStart = ToShot(e.Location);
            _dragged = false;
        };
        _canvas.MouseMove += (_, e) =>
        {
            if (_dragStart is not Point start) return;
            Point now = ToShot(e.Location);
            int size = Math.Max(Math.Abs(now.X - start.X), Math.Abs(now.Y - start.Y));
            if (size < 8) return;
            _dragged = true;
            Select(new Rectangle(now.X < start.X ? start.X - size : start.X,
                                 now.Y < start.Y ? start.Y - size : start.Y, size, size));
        };
        _canvas.MouseUp += (_, _) =>
        {
            if (_dragStart is not Point p) return;
            _dragStart = null;
            if (_dragged) return;
            foreach (var box in _boxes)
                if (box.Contains(p)) { Select(box); return; }
            Select(new Rectangle(p.X - _defaultSize / 2, p.Y - _defaultSize / 2, _defaultSize, _defaultSize));
        };
        _canvas.MouseEnter += (_, _) => _canvas.Focus();
        _canvas.MouseWheel += (_, e) => Grow(e.Delta > 0 ? 2 : -2);

        if (preselect && boxes.Count > 0) Select(boxes[0]);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Point move = keyData switch
        {
            Keys.Left => new Point(-1, 0),
            Keys.Right => new Point(1, 0),
            Keys.Up => new Point(0, -1),
            Keys.Down => new Point(0, 1),
            _ => Point.Empty,
        };
        if (move == Point.Empty || Selection.IsEmpty) return base.ProcessCmdKey(ref msg, keyData);
        var r = Selection;
        r.Offset(move);
        Select(r);
        return true;
    }

    private void Grow(int step)
    {
        if (Selection.IsEmpty) return;
        var r = Selection;
        r.Inflate(step, step);
        if (r.Width >= 12) Select(r);
    }

    private void Select(Rectangle r)
    {
        int size = Math.Min(Math.Max(r.Width, r.Height), Math.Min(_shot.Width, _shot.Height));
        int x = Math.Clamp(r.X + (r.Width - size) / 2, 0, _shot.Width - size);
        int y = Math.Clamp(r.Y + (r.Height - size) / 2, 0, _shot.Height - size);
        Selection = new Rectangle(x, y, size, size);
        _ok.Enabled = true;
        _canvas.Invalidate();
        _preview.Invalidate();
    }

    private RectangleF ImageArea()
    {
        float scale = Math.Min((float)_canvas.ClientSize.Width / _shot.Width,
                               (float)_canvas.ClientSize.Height / _shot.Height);
        float w = _shot.Width * scale, h = _shot.Height * scale;
        return new RectangleF((_canvas.ClientSize.Width - w) / 2, (_canvas.ClientSize.Height - h) / 2, w, h);
    }

    private Point ToShot(Point p)
    {
        var area = ImageArea();
        float scale = Math.Max(0.01f, area.Width / _shot.Width);
        return new Point(Math.Clamp((int)((p.X - area.X) / scale), 0, _shot.Width - 1),
                         Math.Clamp((int)((p.Y - area.Y) / scale), 0, _shot.Height - 1));
    }

    private void PaintCanvas(object? sender, PaintEventArgs e)
    {
        var area = ImageArea();
        float scale = area.Width / _shot.Width;
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(_shot, area);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF View(Rectangle r) => new(area.X + r.X * scale, area.Y + r.Y * scale, r.Width * scale, r.Height * scale);
        using var hintPen = new Pen(Color.Orange, 2f);
        foreach (var box in _boxes)
        {
            var v = View(box);
            g.DrawRectangle(hintPen, v.X, v.Y, v.Width, v.Height);
        }
        if (Selection.IsEmpty) return;
        using var pen = new Pen(Color.DeepSkyBlue, 3f);
        g.DrawEllipse(pen, View(Selection));
    }

    private void PaintPreview(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var circle = new Rectangle(2, 2, _preview.Width - 5, _preview.Height - 5);
        if (Selection.IsEmpty)
        {
            using var pen = new Pen(Color.Gray, 2f);
            g.DrawEllipse(pen, circle);
            return;
        }
        using var path = new GraphicsPath();
        path.AddEllipse(circle);
        g.SetClip(path);
        g.DrawImage(_shot, circle, Selection, GraphicsUnit.Pixel);
    }
}
