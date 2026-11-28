using System;
using System.Collections.Generic;
using System.IO;
using Raylib_cs;

namespace Futgol.Visualizer.Rendering
{
    public enum FontRole
    {
        Regular,
        Medium,
        Bold,
        Condensed,
        ExpandedHeavy,
        Mono,
        MonoBold
    }

    public class AssetManager : IDisposable
    {
        private static readonly (FontRole Role, string FileName)[] FontSpecs =
        {
            (FontRole.Regular, "CruyffSans-Regular.ttf"),
            (FontRole.Medium, "CruyffSans-Medium.ttf"),
            (FontRole.Bold, "CruyffSans-Bold.ttf"),
            (FontRole.Condensed, "CruyffSansCondensed-Medium.ttf"),
            (FontRole.ExpandedHeavy, "CruyffSansExpanded-Heavy.ttf"),
            (FontRole.Mono, "CruyffSansMono-Regular.ttf"),
            (FontRole.MonoBold, "CruyffSansMono-Bold.ttf")
        };

        private static readonly Dictionary<FontRole, Font> _fonts = new();

        public static Font SportsFont => GetFont(FontRole.Regular);

        public static Font GetFont(FontRole role)
        {
            if (_fonts.TryGetValue(role, out Font font) && font.Texture.Id > 0)
                return font;
            if (role != FontRole.Regular && _fonts.TryGetValue(FontRole.Regular, out Font fallback) && fallback.Texture.Id > 0)
                return fallback;
            return Raylib.IsWindowReady() ? Raylib.GetFontDefault() : default;
        }

        public List<Texture2D> BallTextures { get; } = new();
        public int ActiveBallIndex { get; set; } = 0;
        public Texture2D CornerFlagTexture { get; private set; }

        public bool HasBall => BallTextures.Count > 0 && ActiveBallTexture.Id > 0;
        public bool HasCornerFlag => CornerFlagTexture.Id > 0;
        public bool HasSportsFont => _fonts.TryGetValue(FontRole.Regular, out var f) && f.Texture.Id > 0;

        public Texture2D ActiveBallTexture => (BallTextures.Count > 0)
            ? BallTextures[Math.Clamp(ActiveBallIndex, 0, BallTextures.Count - 1)]
            : new Texture2D();

        public void CycleBallVariation()
        {
            if (BallTextures.Count > 1)
            {
                ActiveBallIndex = (ActiveBallIndex + 1) % BallTextures.Count;
            }
        }

        public void LoadAssets(string assetsPath = "assets")
        {
            CornerFlagTexture = TryLoadTexture(Path.Combine(assetsPath, "Corner Flag.png"));

            for (int i = 1; i <= 4; i++)
            {
                var tex = TryLoadTexture(Path.Combine(assetsPath, $"Ball {i}.png"));
                if (tex.Id > 0) BallTextures.Add(tex);
            }

            if (BallTextures.Count == 0)
            {
                var fallback = TryLoadTexture(Path.Combine(assetsPath, "ball.png"));
                if (fallback.Id > 0) BallTextures.Add(fallback);
            }

            LoadBroadcastFonts(assetsPath);
        }

        private void LoadBroadcastFonts(string assetsPath)
        {
            // Complete ASCII + Latin-1 Supplement + Latin Extended-A for European player names
            var codepoints = new List<int>(352);
            for (int c = 32; c <= 126; c++) codepoints.Add(c);
            for (int c = 160; c <= 255; c++) codepoints.Add(c);
            for (int c = 256; c <= 383; c++) codepoints.Add(c);
            int[] cpArray = codepoints.ToArray();

            foreach (var (role, fileName) in FontSpecs)
            {
                string? path = ResolveFontFile(assetsPath, fileName);
                if (path != null)
                {
                    TryLoadFontIntoRole(role, path, cpArray);
                }
            }

            if (!HasSportsFont)
            {
                string? fallbackPath = ResolveFontFile(assetsPath, "bahnschrift.ttf") ?? FindAnyFontFile(assetsPath);
                if (fallbackPath != null)
                {
                    TryLoadFontIntoRole(FontRole.Regular, fallbackPath, cpArray);
                }
            }
        }

        private static void TryLoadFontIntoRole(FontRole role, string fontPath, int[] codepoints)
        {
            var font = Raylib.LoadFontEx(fontPath, 48, codepoints, codepoints.Length);
            if (font.Texture.Id > 0)
            {
                Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear);
                _fonts[role] = font;
            }
        }

        private static string? ResolveFontFile(string assetsPath, string fileName)
        {
            string[] candidates =
            {
                Path.Combine(assetsPath, "fonts", fileName),
                Path.Combine(assetsPath, fileName),
                Path.Combine(AppContext.BaseDirectory, "assets", "fonts", fileName),
                Path.Combine(AppContext.BaseDirectory, "assets", fileName),
                Path.Combine("src", "Futgol.Visualizer", "assets", "fonts", fileName),
                Path.Combine("assets", "fonts", fileName)
            };

            foreach (var path in candidates)
            {
                if (File.Exists(path)) return path;
            }

            return null;
        }

        private static string? FindAnyFontFile(string assetsPath)
        {
            string fontsDir = Path.Combine(assetsPath, "fonts");
            if (Directory.Exists(fontsDir))
            {
                var files = Directory.GetFiles(fontsDir, "*.ttf");
                if (files.Length > 0) return files[0];
            }
            return null;
        }

        private Texture2D TryLoadTexture(string path)
        {
            if (File.Exists(path))
            {
                var tex = Raylib.LoadTexture(path);
                if (tex.Id > 0)
                {
                    Raylib.SetTextureFilter(tex, TextureFilter.Bilinear);
                    return tex;
                }
            }
            return new Texture2D();
        }

        public void Dispose()
        {
            foreach (var b in BallTextures)
            {
                if (b.Id > 0) Raylib.UnloadTexture(b);
            }
            BallTextures.Clear();
            if (HasCornerFlag) Raylib.UnloadTexture(CornerFlagTexture);

            foreach (var font in _fonts.Values)
            {
                if (font.Texture.Id > 0) Raylib.UnloadFont(font);
            }
            _fonts.Clear();
        }
    }
}
