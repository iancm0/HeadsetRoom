# HeadsetRoom - SVG -> PNG -> ICO (sem instalar nada)
# Fonte: headsetroom.svg (principal) e headsetroom-pequeno.svg (16-24 px).
# Rasteriza com o Microsoft Edge em modo headless (ja vem no Windows).
# Uso: powershell -ExecutionPolicy Bypass -File gerar-icone.ps1
# Saidas: headsetroom.ico, headsetroom-256.png, headsetroom-512.png, previa-tamanhos.png
# (a versao antiga, desenhada em System.Drawing, esta em gerar-icone-antigo.ps1)

$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$edge = @("C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "C:\Program Files\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw "Microsoft Edge nao encontrado." }

$main  = (Join-Path $dir 'headsetroom.svg')
$small = (Join-Path $dir 'headsetroom-pequeno.svg')
function Uri($p) { return ([System.Uri]$p).AbsoluteUri }

# tamanho -> svg usado
$sizes = [ordered]@{ '16' = $small; '20' = $small; '24' = $small; '32' = $small; '40' = $main; '48' = $main; '64' = $main; '128' = $main; '256' = $main; '512' = $main }

# monta uma pagina unica com todas as imagens em posicoes conhecidas
$tmp = Join-Path $env:TEMP ("hr-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
$pos = @{}
$html = New-Object System.Text.StringBuilder
[void]$html.Append('<!doctype html><html><head><meta charset="utf-8"><style>html,body{margin:0;background:transparent}img{position:absolute;display:block}</style></head><body>')
$x = 0; $y = 0; $rowH = 0
foreach ($k in $sizes.Keys) {
    $s = [int]$k
    if ($x + $s -gt 1100) { $x = 0; $y += $rowH + 16; $rowH = 0 }
    $pos[$k] = @($x, $y)
    [void]$html.Append(('<img src="{0}" style="left:{1}px;top:{2}px" width="{3}" height="{3}">' -f (Uri $sizes[$k]), $x, $y, $s))
    $x += $s + 16
    if ($s -gt $rowH) { $rowH = $s }
}
[void]$html.Append('</body></html>')
$page = Join-Path $tmp 'pagina.html'
[System.IO.File]::WriteAllText($page, $html.ToString(), (New-Object System.Text.UTF8Encoding($false)))
$shot = Join-Path $tmp 'tela.png'
$H = $y + $rowH + 16

& $edge --headless --disable-gpu --hide-scrollbars --force-device-scale-factor=1 "--user-data-dir=$tmp\perfil" "--screenshot=$shot" "--window-size=1100,$H" --default-background-color=00000000 (Uri $page) | Out-Null
$t = 0
while (-not (Test-Path $shot) -and $t -lt 60) { Start-Sleep -Milliseconds 500; $t++ }
if (-not (Test-Path $shot)) { throw "Edge nao gerou a captura." }
Start-Sleep -Milliseconds 300

Add-Type -AssemblyName System.Drawing
$src = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

public static class HRPack
{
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

    // shot = captura do Edge; spec = "tamanho,x,y;..."
    public static void Pack(string shot, string spec, string dir)
    {
        Dictionary<int, Bitmap> bmps = new Dictionary<int, Bitmap>();
        using (Bitmap full = new Bitmap(shot))
        {
            foreach (string it in spec.Split(';'))
            {
                string[] p = it.Split(',');
                int s = int.Parse(p[0]), x = int.Parse(p[1]), y = int.Parse(p[2]);
                Bitmap b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(full, new Rectangle(0, 0, s, s), new Rectangle(x, y, s, s), GraphicsUnit.Pixel);
                }
                bmps[s] = b;
            }
        }
        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        List<byte[]> imgs = new List<byte[]>();
        foreach (int s in sizes) imgs.Add(s <= 48 ? DibBytes(bmps[s]) : PngBytes(bmps[s]));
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
        bmps[256].Save(Path.Combine(dir, "headsetroom-256.png"), ImageFormat.Png);
        bmps[512].Save(Path.Combine(dir, "headsetroom-512.png"), ImageFormat.Png);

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
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.DrawImageUnscaled(bmps[s], x, y);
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
$spec = (($sizes.Keys | ForEach-Object { "{0},{1},{2}" -f $_, $pos[$_][0], $pos[$_][1] }) -join ';')
[HRPack]::Pack($shot, $spec, $dir)
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Pronto: $dir"
