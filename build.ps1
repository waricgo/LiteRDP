$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$outDir = Join-Path $root "new"
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}
$outExe = Join-Path $outDir "LiteRDP.exe"
$mstscPath = Join-Path $env:WINDIR "System32\mstscax.dll"
$cscPath = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $mstscPath)) {
    throw "Не найден системный компонент mstscax.dll по пути: $mstscPath"
}
if (-not (Test-Path $cscPath)) {
    throw "Не найден компилятор x64 csc.exe по пути: $cscPath"
}

$buildTemp = Join-Path $env:TEMP ("LiteRDP_build_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $buildTemp -Force | Out-Null

try {
    $interopDll = Join-Path $buildTemp "MSTSCLib.dll"
    $iconPath = Join-Path $buildTemp "app.ico"
    $tempExe = Join-Path $buildTemp "LiteRDP.exe"

    Write-Host "[1/3] Генерация MSTSCLib.dll из mstscax.dll..." -ForegroundColor Cyan
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

public sealed class LiteRdpBuildHelper : ITypeLibImporterNotifySink
{
    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern ITypeLib LoadTypeLibEx(string szFile, int regkind);

    public void ReportEvent(ImporterEventKind eventKind, int eventCode, string eventMsg) { }
    public Assembly ResolveRef(object typeLib) { return null; }

    public static void GenerateInterop(string dllSource, string outDllPath)
    {
        ITypeLib tlb = LoadTypeLibEx(dllSource, 2);
        TypeLibConverter conv = new TypeLibConverter();
        AssemblyBuilder asm = conv.ConvertTypeLibToAssembly(
            tlb,
            outDllPath,
            TypeLibImporterFlags.SerializableValueClasses,
            new LiteRdpBuildHelper(),
            null,
            null,
            "MSTSCLib",
            null);
        asm.Save(Path.GetFileName(outDllPath));
    }

    public static void GenerateAppIcon(string outIcoPath)
    {
        int[] sizes = new int[] { 16, 32, 48 };
        byte[][] pngFrames = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            int s = sizes[i];
            using (Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = Math.Max(1f, s * 0.06f);
                float monW = s - pad * 2f;
                float monH = s * 0.72f;
                RectangleF body = new RectangleF(pad, pad, monW, monH);

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    body,
                    Color.FromArgb(255, 25, 118, 210),
                    Color.FromArgb(255, 13, 71, 161),
                    45f))
                using (Pen border = new Pen(Color.FromArgb(255, 144, 202, 249), Math.Max(1f, s * 0.05f)))
                {
                    g.FillRectangle(bg, body);
                    g.DrawRectangle(border, body.X, body.Y, body.Width, body.Height);
                }

                // Inner screen highlight + resize arrows motif
                float inPad = Math.Max(2f, s * 0.16f);
                RectangleF screen = new RectangleF(inPad, inPad, s - inPad * 2f, monH - inPad * 1.4f);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 227, 242, 253)))
                {
                    g.FillRectangle(sb, screen);
                }

                // Stand
                float standW = s * 0.34f;
                float standX = (s - standW) / 2f;
                float standY = pad + monH + Math.Max(1f, s * 0.05f);
                using (SolidBrush standBrush = new SolidBrush(Color.FromArgb(255, 21, 101, 192)))
                {
                    g.FillRectangle(standBrush, standX, standY, standW, Math.Max(2f, s * 0.10f));
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngFrames[i] = ms.ToArray();
                }
            }
        }

        using (FileStream fs = new FileStream(outIcoPath, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0); // reserved
            bw.Write((ushort)1); // type = ICO
            bw.Write((ushort)sizes.Length);

            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = (byte)sizes[i];
                bw.Write(dim);
                bw.Write(dim);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)pngFrames[i].Length);
                bw.Write((uint)offset);
                offset += pngFrames[i].Length;
            }
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write(pngFrames[i]);
            }
        }
    }
}
"@ -ReferencedAssemblies System.Drawing

    [LiteRdpBuildHelper]::GenerateInterop($mstscPath, $interopDll)
    [LiteRdpBuildHelper]::GenerateAppIcon($iconPath)

    if (-not (Test-Path $interopDll)) {
        throw "Не удалось сгенерировать MSTSCLib.dll"
    }

    Write-Host "[2/3] Компиляция LiteRDP.exe (x64)..." -ForegroundColor Cyan
    $csFiles = Get-ChildItem -Path $srcDir -Recurse -Filter "*.cs" | ForEach-Object { $_.FullName }
    if (-not $csFiles -or $csFiles.Count -eq 0) {
        throw "Не найдены исходные файлы *.cs в $srcDir"
    }

    $locFile = Join-Path $srcDir "Localization\strings.txt"
    if (-not (Test-Path $locFile)) {
        throw "Не найден файл локализации: $locFile"
    }

    $manifestFile = Join-Path $srcDir "app.manifest"
    if (-not (Test-Path $manifestFile)) {
        throw "Не найден манифест приложения: $manifestFile"
    }

    $cscArgs = @(
        "/nologo",
        "/target:winexe",
        "/platform:x64",
        "/optimize+",
        "/langversion:5",
        "/out:$tempExe",
        "/win32icon:$iconPath",
        "/win32manifest:$manifestFile",
        "/reference:System.dll",
        "/reference:System.Core.dll",
        "/reference:System.Drawing.dll",
        "/reference:System.Windows.Forms.dll",
        "/reference:System.Runtime.Serialization.dll",
        "/reference:System.Security.dll",
        "/reference:System.Management.dll",
        "/reference:System.Xml.dll",
        "/reference:$interopDll",
        "/resource:$interopDll,MSTSCLib.dll",
        "/resource:$iconPath,app.ico",
        "/resource:$locFile,strings.txt"
    ) + $csFiles

    & $cscPath @cscArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Ошибка компиляции csc.exe (код $LASTEXITCODE)"
    }

    Write-Host "[3/3] Копирование LiteRDP.exe в рабочую папку..." -ForegroundColor Cyan
    Copy-Item -Path $tempExe -Destination $outExe -Force

    $fi = Get-Item $outExe
    Write-Host ("Готово! Собран файл {0} ({1:N1} КБ)" -f $fi.FullName, ($fi.Length / 1KB)) -ForegroundColor Green
}
finally {
    Remove-Item $buildTemp -Recurse -Force -ErrorAction SilentlyContinue
}
