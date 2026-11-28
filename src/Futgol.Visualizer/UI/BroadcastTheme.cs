namespace Futgol.Visualizer.UI
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Numerics;
    using Futgol.Engine.Events;
    using Futgol.Visualizer.Rendering;
    using Raylib_cs;

    public readonly struct HudCommandResult
    {
        public bool TogglePause { get; init; }
        public float? SetSimSpeed { get; init; }
        public bool SpeedTriggeredByKeyboard { get; init; }
        public bool TriggerNewMatch { get; init; }
        public bool TriggerApplyUpdate { get; init; }
        public bool ToggleLanes { get; init; }
        public bool ToggleOffside { get; init; }
        public bool ToggleAnchors { get; init; }
        public bool ToggleVectors { get; init; }
        public bool ToggleActionLog { get; init; }
    }

    public static class BroadcastTheme
    {
        public const int TopBarHeight = 52;
        public const int BottomBarHeight = 60;
        public const int InspectorDockWidth = 304;
        public const int EventDrawerDockWidth = 288;
        public const float DefaultFontSpacing = 0.8f;

        // Strict Achromatic Neutral Grays (R=G=B: calibrated charcoal ground & elevated tonal steps, zero blue/slate/cream)
        public static readonly Color GroundCanvas = new(17, 17, 17, 255);     // #111111
        public static readonly Color BarBg = new(21, 21, 21, 252);            // #151515
        public static readonly Color Surface1 = new(26, 26, 26, 252);         // #1A1A1A
        public static readonly Color Surface2 = new(34, 34, 34, 255);         // #222222
        public static readonly Color Surface3 = new(44, 44, 44, 255);         // #2C2C2C
        public static readonly Color Divider = new(40, 40, 40, 255);          // #282828
        public static readonly Color BorderSubtle = new(48, 48, 48, 255);     // #303030
        public static readonly Color BorderStrong = new(74, 74, 74, 255);     // #4A4A4A

        // Achromatic Accessible Ink Palette (WCAG AA/AAA verified on #1A1A1A / #222222)
        public static readonly Color InkPrimary = new(242, 242, 242, 255);    // #F2F2F2 (~14.9:1 on #1A1A1A)
        public static readonly Color InkSecondary = new(181, 181, 181, 255);  // #B5B5B5 (~8.0:1 on #1A1A1A)
        public static readonly Color InkMuted = new(148, 148, 148, 255);      // #949494 (~5.4:1 on #1A1A1A, ~4.8:1 on #222222)

        // Restrained Shared Accent Budget (1 primary interactive accent + strict match-rule signals)
        public static readonly Color ActiveAccent = new(228, 228, 228, 255);  // Crisp neutral active underline/highlight
        public static readonly Color LiveStatus = new(76, 175, 116, 255);     // Optically balanced pitch-emerald (live play / goal)
        public static readonly Color SignalAmber = new(218, 158, 62, 255);    // Set-piece / pause / warning
        public static readonly Color AmberBg = new(34, 28, 20, 255);
        public static readonly Color RedCard = new(212, 62, 62, 255);         // Law 12 sending-off
        public static readonly Color YellowCard = new(228, 186, 48, 255);     // Law 12 caution

        public static string Fmt1(float v) => v.ToString("F1", CultureInfo.InvariantCulture);
        public static string Fmt2(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
        public static string Fmt0(float v) => v.ToString("F0", CultureInfo.InvariantCulture);

        public static void DrawText(string text, float x, float y, float fontSize, Color color, float spacing = DefaultFontSpacing, FontRole role = FontRole.Regular)
        {
            if (string.IsNullOrEmpty(text)) return;
            Raylib.DrawTextEx(AssetManager.GetFont(role), text, new Vector2(MathF.Round(x), MathF.Round(y)), fontSize, spacing, color);
        }

        public static Vector2 Measure(string text, float fontSize, float spacing = DefaultFontSpacing, FontRole role = FontRole.Regular)
        {
            if (string.IsNullOrEmpty(text)) return Vector2.Zero;
            return Raylib.MeasureTextEx(AssetManager.GetFont(role), text, fontSize, spacing);
        }

        public static float MeasureWidth(string text, float fontSize, float spacing = DefaultFontSpacing, FontRole role = FontRole.Regular)
        {
            return Measure(text, fontSize, spacing, role).X;
        }

        public static void DrawCenteredText(string text, Vector2 center, float fontSize, Color color, float spacing = DefaultFontSpacing, FontRole role = FontRole.Regular)
        {
            Vector2 sz = Measure(text, fontSize, spacing, role);
            DrawText(text, center.X - sz.X * 0.5f, center.Y - sz.Y * 0.5f, fontSize, color, spacing, role);
        }

        public static string TruncateToWidth(string text, float fontSize, float maxWidth, float spacing = DefaultFontSpacing)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (MeasureWidth(text, fontSize, spacing) <= maxWidth) return text;
            const string ellipsis = "...";
            float ellW = MeasureWidth(ellipsis, fontSize, spacing);
            if (maxWidth <= ellW) return ellipsis;

            int hi = text.Length;
            int lo = 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (MeasureWidth(text.AsSpan(0, mid).ToString(), fontSize, spacing) + ellW <= maxWidth)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            return text.Substring(0, Math.Max(0, lo)).TrimEnd() + ellipsis;
        }

        public static int DrawWrappedLines(
            string text,
            float x,
            float y,
            float fontSize,
            float maxWidth,
            float lineHeight,
            int maxLines,
            Color color)
        {
            if (string.IsNullOrEmpty(text) || maxLines <= 0) return 0;

            string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string currentLine = string.Empty;
            int lineIdx = 0;

            for (int i = 0; i < words.Length; i++)
            {
                string candidate = string.IsNullOrEmpty(currentLine) ? words[i] : $"{currentLine} {words[i]}";
                if (MeasureWidth(candidate, fontSize) <= maxWidth)
                {
                    currentLine = candidate;
                }
                else
                {
                    if (lineIdx == maxLines - 1)
                    {
                        string remainder = string.IsNullOrEmpty(currentLine)
                            ? words[i]
                            : $"{currentLine} {string.Join(' ', words, i, words.Length - i)}";
                        DrawText(TruncateToWidth(remainder, fontSize, maxWidth), x, y + lineIdx * lineHeight, fontSize, color);
                        return maxLines;
                    }

                    if (!string.IsNullOrEmpty(currentLine))
                    {
                        DrawText(currentLine, x, y + lineIdx * lineHeight, fontSize, color);
                        lineIdx++;
                    }
                    currentLine = words[i];
                }
            }

            if (!string.IsNullOrEmpty(currentLine) && lineIdx < maxLines)
            {
                DrawText(TruncateToWidth(currentLine, fontSize, maxWidth), x, y + lineIdx * lineHeight, fontSize, color);
                lineIdx++;
            }

            return lineIdx;
        }

        /// <summary>
        /// Exact solver for CSS cubic-bezier(0.23, 1, 0.32, 1) (Emil Kowalski --ease-out).
        /// </summary>
        public static float EaseOutKowalski(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;

            const float x1 = 0.23f;
            const float x2 = 0.32f;

            float u = t;
            for (int iter = 0; iter < 4; iter++)
            {
                float inv = 1f - u;
                float x = 3f * inv * inv * u * x1 + 3f * inv * u * u * x2 + u * u * u;
                float dx = 3f * inv * inv * x1 + 6f * inv * u * (x2 - x1) + 3f * u * u * (1f - x2);
                if (MathF.Abs(dx) < 1e-4f) break;
                u = Math.Clamp(u - (x - t) / dx, 0f, 1f);
            }

            float invU = 1f - u;
            return Math.Clamp(3f * invU * invU * u + 3f * invU * u * u + u * u * u, 0f, 1f);
        }

        public static Color WithAlpha(Color c, float alphaScale)
        {
            byte a = (byte)Math.Clamp((int)(c.A * alphaScale), 0, 255);
            return new Color(c.R, c.G, c.B, a);
        }

        public static Color FromRgba(uint rgba) => new(
            (byte)((rgba >> 24) & 0xFF),
            (byte)((rgba >> 16) & 0xFF),
            (byte)((rgba >> 8) & 0xFF),
            (byte)(rgba & 0xFF));

        public static Color BrightenForDarkUi(Color c, float factor = 0.38f)
        {
            byte r = (byte)Math.Clamp((int)(c.R + (255 - c.R) * factor), 0, 255);
            byte g = (byte)Math.Clamp((int)(c.G + (255 - c.G) * factor), 0, 255);
            byte b = (byte)Math.Clamp((int)(c.B + (255 - c.B) * factor), 0, 255);
            return new Color(r, g, b, (byte)255);
        }

        public static bool DrawChipButton(
            Rectangle rect,
            string label,
            bool isActive,
            Color activeAccent,
            Vector2 mousePos,
            bool mouseDown,
            bool mouseReleased,
            out bool isHovered,
            float fontSize = 12f)
        {
            isHovered = Raylib.CheckCollisionPointRec(mousePos, rect);
            bool isPressed = isHovered && mouseDown;

            Rectangle drawRect = isPressed
                ? new Rectangle(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f)
                : rect;

            Color bg = isActive
                ? Surface2
                : (isPressed ? Surface3 : (isHovered ? Surface2 : Surface1));
            Color border = isActive
                ? BorderStrong
                : (isHovered ? BorderStrong : BorderSubtle);
            Color ink = isActive ? InkPrimary : (isHovered ? InkPrimary : InkSecondary);

            Raylib.DrawRectangleRec(drawRect, bg);
            Raylib.DrawRectangleLinesEx(drawRect, 1.0f, border);

            if (isActive)
            {
                Raylib.DrawRectangle((int)drawRect.X + 1, (int)(drawRect.Y + drawRect.Height - 2), (int)drawRect.Width - 2, 2, activeAccent);
            }

            DrawCenteredText(label, new Vector2(drawRect.X + drawRect.Width * 0.5f, drawRect.Y + drawRect.Height * 0.5f), fontSize, ink, DefaultFontSpacing, FontRole.Medium);
            return isHovered && mouseReleased;
        }

        public static string NormalizeDecimalCommas(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(',') < 0) return text;
            char[]? buf = null;
            for (int i = 1; i + 1 < text.Length; i++)
            {
                if (text[i] == ',' && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1]))
                {
                    buf ??= text.ToCharArray();
                    buf[i] = '.';
                }
            }
            return buf != null ? new string(buf) : text;
        }

        public static string CleanEventDescription(MatchEvent ev)
        {
            string desc = ev.Description ?? string.Empty;
            int exIdx = desc.IndexOf("! ", StringComparison.Ordinal);
            if (exIdx > 0 && exIdx < 32)
            {
                string head = desc.Substring(0, exIdx);
                int bracketIdx = head.IndexOf('[');
                string verbPart = (bracketIdx >= 0 ? head.Substring(0, bracketIdx) : head).TrimEnd();
                bool hasLetter = false;
                bool allCapsVerb = verbPart.Length >= 2;
                for (int i = 0; i < verbPart.Length; i++)
                {
                    char c = verbPart[i];
                    if (char.IsLetter(c))
                    {
                        hasLetter = true;
                        if (!char.IsUpper(c))
                        {
                            allCapsVerb = false;
                            break;
                        }
                    }
                }
                if (allCapsVerb && hasLetter && (bracketIdx < 0 || head.EndsWith(']')))
                {
                    desc = desc.Substring(exIdx + 2);
                }
            }
            return NormalizeDecimalCommas(desc.Trim());
        }
    }
}
