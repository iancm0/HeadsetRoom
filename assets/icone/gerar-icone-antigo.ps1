# HeadsetRoom - gerador do icone (System.Drawing, sem dependencias externas)
# Uso: powershell -ExecutionPolicy Bypass -File gerar-icone.ps1
# Saidas (na mesma pasta do script): headsetroom.ico, headsetroom-256.png,
# headsetroom-512.png, previa-tamanhos.png

$src = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

public static class HR
{
    // Paleta aprovada: Voz #7DB9FF -> Jogo #A58BFF, levemente escurecida para dar contraste ao branco
    static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb(255,
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }
    static Color CTop { get { return Mix(Color.FromArgb(0x7D, 0xB9, 0xFF), Color.FromArgb(0x10, 0x20, 0x58), 0.16); } }
    static Color CBot { get { return Mix(Color.FromArgb(0xA5, 0x8B, 0xFF), Color.FromArgb(0x24, 0x10, 0x60), 0.20); } }

    static GraphicsPath RR(float x, float y, float w, float h, float r)
    {
        float d = r * 2f;
        if (d > w) d = w;
        if (d > h) d = h;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Bitmap Render(int s)
    {
        Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);
            if (s <= 24) Simple(g, s); else Full(g, s);
        }
        return bmp;
    }

    // ---------- versao simplificada (16-24 px), alinhada ao pixel ----------
    static void Simple(Graphics g, int s)
    {
        float m = 1f;
        float side = s - 2 * m;
        float rad = (s <= 16) ? 3.5f : 4.5f;
        using (GraphicsPath bg = RR(m, m, side, side, rad))
        {
            using (LinearGradientBrush br = new LinearGradientBrush(new PointF(m, m), new PointF(s - m, s - m), CTop, CBot))
                g.FillPath(br, bg);

            // brilho de vidro no topo
            GraphicsPath old = null;
            g.SetClip(bg);
            RectangleF gl = new RectangleF(0, 0, s, s * 0.52f);
            using (LinearGradientBrush gb = new LinearGradientBrush(gl, Color.FromArgb(78, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            { gb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(gb, gl); }
            g.ResetClip();
            if (old != null) old.Dispose();

            // aro de luz (1 px, mais forte no topo)
            using (LinearGradientBrush rb = new LinearGradientBrush(new PointF(0, m), new PointF(0, s - m), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(25, 255, 255, 255)))
            using (Pen rp = new Pen(rb, 1f))
            using (GraphicsPath rim = RR(m + 0.5f, m + 0.5f, side - 1f, side - 1f, rad - 0.5f))
                g.DrawPath(rp, rim);
        }

        // fone: inteiro em pixels
        int cx = s / 2;
        int cy = (int)Math.Floor(s * 0.5 + 0.5);
        int Ro = (int)Math.Floor(s * 0.33 + 0.5);
        int t = (int)Math.Floor(s * 0.10 + 0.5);
        if (t < 2) t = 2;
        int w = 2 * (int)Math.Floor(s * 0.10 + 0.5);
        int ch = (int)Math.Floor(s * 0.30 + 0.5);
        int Ri = Ro - t;
        int cupTop = cy - 1;
        if (s >= 20)
        {
            DrawHeadsetSimple(g, cx, cy + 1, Ro, Ri, w, ch, cupTop + 1, Color.FromArgb(48, 10, 15, 60));
        }
        DrawHeadsetSimple(g, cx, cy, Ro, Ri, w, ch, cupTop, Color.White);
    }

    static void DrawHeadsetSimple(Graphics g, int cx, int cy, int Ro, int Ri, int w, int ch, int cupTop, Color col)
    {
        using (SolidBrush b = new SolidBrush(col))
        {
            using (GraphicsPath ring = new GraphicsPath())
            {
                ring.AddArc(cx - Ro, cy - Ro, 2 * Ro, 2 * Ro, 180, 180);
                ring.AddLine(cx + Ro, cy, cx + Ri, cy);
                ring.AddArc(cx - Ri, cy - Ri, 2 * Ri, 2 * Ri, 0, -180);
                ring.CloseFigure();
                g.FillPath(b, ring);
            }
            float cr = 1.8f;
            using (GraphicsPath l = RR(cx - Ro - 1, cupTop, w, ch, cr))
                g.FillPath(b, l);
            using (GraphicsPath r = RR(cx + Ro + 1 - w, cupTop, w, ch, cr))
                g.FillPath(b, r);
        }
    }

    // ---------- versao completa (32 px ou mais) ----------
    static void Full(Graphics g, int s)
    {
        float S = s;
        float m = Math.Max(1.5f, S * 0.05f);
        float side = S - 2 * m;
        float rad = side * 0.235f;

        using (GraphicsPath bg = RR(m, m, side, side, rad))
        {
            using (LinearGradientBrush br = new LinearGradientBrush(new PointF(m, m), new PointF(S - m, S - m), CTop, CBot))
                g.FillPath(br, bg);

            g.SetClip(bg);

            // luz suave vindo do canto superior esquerdo
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(-S * 0.25f, -S * 0.35f, S * 1.0f, S * 0.95f);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb(50, 255, 255, 255);
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                    pg.CenterPoint = new PointF(S * 0.25f, S * 0.12f);
                    g.FillPath(pg, gp);
                }
            }

            // sombra interna discreta (escurece a base)
            RectangleF lowR = new RectangleF(0, S * 0.55f, S, S * 0.5f);
            using (LinearGradientBrush lb = new LinearGradientBrush(lowR, Color.FromArgb(0, 10, 10, 50), Color.FromArgb(48, 10, 10, 50), 90f))
            { lb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(lb, lowR); }

            // brilho especular: calota curva no topo
            using (GraphicsPath cap = new GraphicsPath())
            {
                float top = m;
                cap.AddArc(m - S * 0.20f, top - S * 0.62f, side + S * 0.40f, S * 1.20f, 0, 180);
                cap.CloseFigure();
                RectangleF cb = new RectangleF(0, top, S, S * 0.58f);
                using (LinearGradientBrush gb = new LinearGradientBrush(cb, Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                { gb.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(gb, cap); }
            }
            g.ResetClip();

            // aro de luz fino (mais forte no topo, tenue embaixo)
            float pw = Math.Max(1f, S * 0.014f);
            using (GraphicsPath rim = RR(m + pw / 2, m + pw / 2, side - pw, side - pw, rad - pw / 2))
            {
                LinearGradientBrush rb = new LinearGradientBrush(new PointF(0, m), new PointF(0, S - m), Color.White, Color.White);
                ColorBlend cbld = new ColorBlend(4);
                cbld.Positions = new float[] { 0f, 0.35f, 0.75f, 1f };
                cbld.Colors = new Color[] {
                    Color.FromArgb(210, 255, 255, 255),
                    Color.FromArgb(50, 255, 255, 255),
                    Color.FromArgb(30, 220, 215, 255),
                    Color.FromArgb(120, 200, 190, 255) };
                rb.InterpolationColors = cbld;
                using (Pen rp = new Pen(rb, pw))
                    g.DrawPath(rp, rim);
                rb.Dispose();
            }
        }

        // fone de ouvido
        float cx = S * 0.5f;
        float cy = S * 0.52f;
        float th = (s < 64) ? S * 0.098f : S * 0.078f;     // espessura da tiara
        float r = S * 0.255f;                               // raio da linha central
        float cw = (s < 64) ? S * 0.185f : S * 0.165f;      // largura da concha
        float chh = S * 0.285f;                             // altura da concha
        float cTop = cy - S * 0.035f;

        // sombra projetada (3 passadas suaves)
        for (int i = 3; i >= 1; i--)
        {
            float off = S * 0.010f * i;
            int a = 26;
            Headset(g, cx, cy + off, r, th + S * 0.006f * i, cw + S * 0.006f * i, chh, cTop + off, Color.FromArgb(a, 12, 10, 60), null, S);
        }
        Headset(g, cx, cy, r, th, cw, chh, cTop, Color.White, "full", S);
    }

    static void Headset(Graphics g, float cx, float cy, float r, float th, float cw, float chh, float cTop, Color col, string mode, float S)
    {
        using (Pen p = new Pen(col, th))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            // tiara: semicirculo + pequenas pernas ate o topo das conchas
            g.DrawArc(p, cx - r, cy - r, 2 * r, 2 * r, 180, 180);
        }
        using (Pen p2 = new Pen(col, th))
        {
            p2.StartCap = LineCap.Flat;
            p2.EndCap = LineCap.Flat;
            g.DrawLine(p2, cx - r, cy, cx - r, cTop + chh * 0.4f);
            g.DrawLine(p2, cx + r, cy, cx + r, cTop + chh * 0.4f);
        }
        float rad = cw * 0.46f;
        float lx = cx - r - cw / 2f;
        float rx = cx + r - cw / 2f;
        using (GraphicsPath l = RR(lx, cTop, cw, chh, rad))
        using (GraphicsPath rr = RR(rx, cTop, cw, chh, rad))
        {
            if (mode == null)
            {
                using (SolidBrush b = new SolidBrush(col)) { g.FillPath(b, l); g.FillPath(b, rr); }
            }
            else
            {
                RectangleF bl = new RectangleF(lx, cTop, cw, chh);
                using (LinearGradientBrush b1 = new LinearGradientBrush(bl, Color.White, Color.FromArgb(255, 214, 224, 255), 90f))
                    g.FillPath(b1, l);
                RectangleF br = new RectangleF(rx, cTop, cw, chh);
                using (LinearGradientBrush b2 = new LinearGradientBrush(br, Color.White, Color.FromArgb(255, 214, 224, 255), 90f))
                    g.FillPath(b2, rr);

                if (S >= 96)
                {
                    // almofada interna da concha (lado de dentro): detalhe sutil
                    float iw = cw * 0.34f;
                    float ih = chh * 0.62f;
                    float iy = cTop + (chh - ih) / 2f;
                    using (SolidBrush pad = new SolidBrush(Color.FromArgb(46, 70, 80, 200)))
                    {
                        using (GraphicsPath pl = RR(lx + cw - iw - cw * 0.14f, iy, iw, ih, iw * 0.5f)) g.FillPath(pad, pl);
                        using (GraphicsPath pr = RR(rx + cw * 0.14f, iy, iw, ih, iw * 0.5f)) g.FillPath(pad, pr);
                    }
                }
            }
        }
    }

    // ---------- ICO ----------
    static byte[] PngBytes(Bitmap b)
    {
        using (MemoryStream ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
    }

    static byte[] DibBytes(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] raw = new byte[bd.Stride * h];
        Marshal.Copy(bd.Scan0, raw, 0, raw.Length);
        int stride = bd.Stride;
        b.UnlockBits(bd);
        int maskStride = ((w + 31) / 32) * 4;
        MemoryStream ms = new MemoryStream();
        BinaryWriter bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
        bw.Write(0); bw.Write(w * h * 4 + maskStride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = h - 1; y >= 0; y--) bw.Write(raw, y * stride, w * 4);
        bw.Write(new byte[maskStride * h]);
        bw.Flush();
        return ms.ToArray();
    }

    public static void Build(string dir)
    {
        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        List<byte[]> imgs = new List<byte[]>();
        foreach (int s in sizes)
        {
            using (Bitmap b = Render(s))
                imgs.Add(s <= 48 ? DibBytes(b) : PngBytes(b));
        }
        using (FileStream fs = new FileStream(Path.Combine(dir, "headsetroom.ico"), FileMode.Create))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s)); bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(imgs[i].Length); bw.Write(off);
                off += imgs[i].Length;
            }
            for (int i = 0; i < sizes.Length; i++) bw.Write(imgs[i]);
        }

        using (Bitmap b = Render(256)) b.Save(Path.Combine(dir, "headsetroom-256.png"), ImageFormat.Png);
        using (Bitmap b = Render(512)) b.Save(Path.Combine(dir, "headsetroom-512.png"), ImageFormat.Png);

        // folha de previa (1:1, sem escala)
        int[] ps = new int[] { 16, 24, 32, 48, 64, 128, 256 };
        int pad = 28, rowH = 256 + 2 * pad + 20;
        int totalW = pad;
        foreach (int s in ps) totalW += s + pad;
        using (Bitmap sheet = new Bitmap(totalW, rowH * 2, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            for (int row = 0; row < 2; row++)
            {
                Color bgc = row == 0 ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3);
                Color fg = row == 0 ? Color.FromArgb(0xB0, 0xB0, 0xB0) : Color.FromArgb(0x55, 0x55, 0x55);
                using (SolidBrush bb = new SolidBrush(bgc)) g.FillRectangle(bb, 0, row * rowH, totalW, rowH);
                int x = pad;
                foreach (int s in ps)
                {
                    int y = row * rowH + pad + (256 - s) / 2;
                    using (Bitmap ic = Render(s))
                    {
                        g.CompositingMode = CompositingMode.SourceOver;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImageUnscaled(ic, x, y);
                    }
                    using (Font f = new Font("Segoe UI", 9f))
                    using (SolidBrush tb = new SolidBrush(fg))
                        g.DrawString(s.ToString() + " px", f, tb, x, row * rowH + pad + 256 + 6);
                    x += s + pad;
                }
            }
            sheet.Save(Path.Combine(dir, "previa-tamanhos.png"), ImageFormat.Png);
        }
    }
}
'@

Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
[HR]::Build($PSScriptRoot)
Write-Host "Pronto: $PSScriptRoot"
