using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Futgol.Visualizer.Core
{
    public sealed class UpdateManifest
    {
        public string Version { get; set; } = "";
        public string ReleaseDate { get; set; } = "";
        public string Changelog { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string? Sha256 { get; set; }
        public bool Mandatory { get; set; }
    }

    public static class UpdateManager
    {
        public const string DefaultFeedUrl = "https://github.com/Y-GMR/Futgol/releases/latest/download/version.json";
        private const long MinBundleBytes = 10_000_000L;

        public static readonly string CurrentVersion = GetCurrentVersionString();

        private static readonly HttpClient _feedClient = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly HttpClient _downloadClient = new() { Timeout = TimeSpan.FromMinutes(3) };

        private static string GetCurrentVersionString()
        {
            try
            {
                var asm = typeof(UpdateManager).Assembly;
                var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (infoAttr != null && !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
                {
                    string clean = infoAttr.InformationalVersion.Split('+')[0].Trim();
                    if (!string.IsNullOrEmpty(clean))
                        return clean;
                }

                var asmVer = asm.GetName().Version;
                if (asmVer != null && (asmVer.Major > 0 || asmVer.Minor > 0 || asmVer.Build > 0))
                {
                    return $"{Math.Max(0, asmVer.Major)}.{Math.Max(0, asmVer.Minor)}.{Math.Max(0, asmVer.Build)}";
                }
            }
            catch
            {
                // Fallback to initial pre-alpha baseline below
            }

            return "0.1.0-prealpha.1";
        }

        public static int CompareSemVer(string? left, string? right)
        {
            if (!TryParseSemVer(left, out var l) || !TryParseSemVer(right, out var r))
                return 0;

            int cmp = l.Major.CompareTo(r.Major);
            if (cmp != 0) return cmp;
            cmp = l.Minor.CompareTo(r.Minor);
            if (cmp != 0) return cmp;
            cmp = l.Patch.CompareTo(r.Patch);
            if (cmp != 0) return cmp;

            bool leftHasPre = l.PreSegments.Length > 0;
            bool rightHasPre = r.PreSegments.Length > 0;
            if (!leftHasPre && !rightHasPre) return 0;
            if (!leftHasPre) return 1;  // Stable release > any pre-release
            if (!rightHasPre) return -1;

            int minLen = Math.Min(l.PreSegments.Length, r.PreSegments.Length);
            for (int i = 0; i < minLen; i++)
            {
                string a = l.PreSegments[i];
                string b = r.PreSegments[i];
                bool aNum = int.TryParse(a, out int ai);
                bool bNum = int.TryParse(b, out int bi);

                if (aNum && bNum)
                {
                    cmp = ai.CompareTo(bi);
                    if (cmp != 0) return cmp;
                }
                else if (aNum != bNum)
                {
                    return aNum ? -1 : 1; // SemVer: numeric identifiers < non-numeric identifiers
                }
                else if (i == 0 && TryGetStageRank(a, out int rankA) && TryGetStageRank(b, out int rankB))
                {
                    cmp = rankA.CompareTo(rankB);
                    if (cmp != 0) return cmp;
                }
                else
                {
                    cmp = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    if (cmp != 0) return cmp;
                }
            }

            return l.PreSegments.Length.CompareTo(r.PreSegments.Length);
        }

        private static bool TryGetStageRank(string label, out int rank)
        {
            switch (label.ToLowerInvariant())
            {
                case "dev":
                case "prealpha":
                case "pre-alpha":
                    rank = 0;
                    return true;
                case "alpha":
                    rank = 1;
                    return true;
                case "beta":
                    rank = 2;
                    return true;
                case "rc":
                    rank = 3;
                    return true;
                default:
                    rank = -1;
                    return false;
            }
        }

        private static bool TryParseSemVer(string? raw, out (int Major, int Minor, int Patch, string[] PreSegments) parsed)
        {
            parsed = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(1);

            string coreAndPre = trimmed.Split('+')[0];
            int dashIdx = coreAndPre.IndexOf('-');
            string corePart = dashIdx >= 0 ? coreAndPre.Substring(0, dashIdx) : coreAndPre;
            string prePart = dashIdx >= 0 ? coreAndPre.Substring(dashIdx + 1) : "";

            string[] nums = corePart.Split('.');
            if (nums.Length < 2 || nums.Length > 3) return false;
            if (!int.TryParse(nums[0], out int major) || major < 0) return false;
            if (!int.TryParse(nums[1], out int minor) || minor < 0) return false;

            int patch = 0;
            if (nums.Length == 3 && (!int.TryParse(nums[2], out patch) || patch < 0))
                return false;

            string[] preSegs = string.IsNullOrEmpty(prePart)
                ? Array.Empty<string>()
                : prePart.Split('.', StringSplitOptions.RemoveEmptyEntries);

            parsed = (major, minor, patch, preSegs);
            return true;
        }

        public static bool IsAllowedUpdateUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;

            if (string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                return uri.AbsolutePath.StartsWith("/Y-GMR/Futgol/", StringComparison.OrdinalIgnoreCase);

            return string.Equals(uri.Host, "objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.Host, "release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<(bool HasUpdate, UpdateManifest? Manifest, string Message)> CheckForUpdatesAsync(string feedUrl = DefaultFeedUrl)
        {
            if (!IsAllowedUpdateUrl(feedUrl))
                return (false, null, "Update feed URL rejected.");

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, feedUrl);
                req.Headers.UserAgent.ParseAdd($"Futgol-Visualizer/{CurrentVersion}");
                req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };

                using var resp = await _feedClient.SendAsync(req);
                resp.EnsureSuccessStatusCode();

                string json = await resp.Content.ReadAsStringAsync();
                var manifest = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version))
                    return (false, null, "Invalid update manifest.");

                if (CompareSemVer(manifest.Version, CurrentVersion) > 0)
                    return (true, manifest, $"Update v{manifest.Version} available.");

                return (false, manifest, $"Up to date (v{CurrentVersion}).");
            }
            catch (Exception ex)
            {
                return (false, null, $"Update check skipped: {ex.Message}");
            }
        }

        public static async Task<string> DownloadAndStageUpdateAsync(UpdateManifest manifest)
        {
            ArgumentNullException.ThrowIfNull(manifest);

            if (!IsAllowedUpdateUrl(manifest.DownloadUrl))
                throw new InvalidOperationException("Update download URL is not from an allowed origin.");

            if (string.IsNullOrWhiteSpace(manifest.Sha256))
                throw new InvalidOperationException("Update manifest did not include a SHA256 checksum.");

            string updatesRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Futgol", "Updates");
            Directory.CreateDirectory(updatesRoot);

            string tempFile = Path.Combine(updatesRoot, $"Futgol_Update_{Guid.NewGuid():N}.tmp");
            string stagedDir = Path.Combine(updatesRoot, "staged");

            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, manifest.DownloadUrl))
                {
                    req.Headers.UserAgent.ParseAdd($"Futgol-Visualizer/{CurrentVersion}");
                    using var response = await _downloadClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode();

                    long expectedLength = response.Content.Headers.ContentLength ?? -1L;
                    long totalRead = 0;

                    using (var netStream = await response.Content.ReadAsStreamAsync())
                    using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        byte[] buffer = new byte[81920];
                        int bytesRead;
                        while ((bytesRead = await netStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            await fs.WriteAsync(buffer, 0, bytesRead);
                            totalRead += bytesRead;
                        }
                    }

                    if (expectedLength > 0 && totalRead < expectedLength)
                        throw new IOException($"Download truncated ({totalRead} of {expectedLength} bytes).");

                    if (totalRead < MinBundleBytes)
                        throw new IOException($"Downloaded bundle too small ({totalRead} bytes).");
                }

                string actualHash;
                using (var sha = SHA256.Create())
                using (var verifyStream = File.OpenRead(tempFile))
                {
                    byte[] hashBytes = await sha.ComputeHashAsync(verifyStream);
                    actualHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
                }

                string expectedHash = manifest.Sha256.Trim().ToLowerInvariant();
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"SHA256 mismatch: expected {expectedHash}, got {actualHash}.");

                if (Directory.Exists(stagedDir))
                    Directory.Delete(stagedDir, recursive: true);
                Directory.CreateDirectory(stagedDir);

                string fullStagedRoot = Path.GetFullPath(stagedDir);
                if (!fullStagedRoot.EndsWith(Path.DirectorySeparatorChar))
                    fullStagedRoot += Path.DirectorySeparatorChar;

                using (var archive = ZipFile.OpenRead(tempFile))
                {
                    foreach (var entry in archive.Entries)
                    {
                        string destPath = Path.GetFullPath(Path.Combine(stagedDir, entry.FullName));
                        if (!destPath.StartsWith(fullStagedRoot, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Unsafe archive path rejected: {entry.FullName}");

                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(destPath);
                        }
                        else
                        {
                            string? parentDir = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(parentDir))
                                Directory.CreateDirectory(parentDir);
                            entry.ExtractToFile(destPath, overwrite: true);
                        }
                    }
                }

                string stagedExe = Path.Combine(stagedDir, "Futgol.Visualizer.exe");
                if (!File.Exists(stagedExe) || new FileInfo(stagedExe).Length < MinBundleBytes)
                    throw new InvalidDataException("Staged archive does not contain a valid Futgol.Visualizer.exe.");

                return stagedDir;
            }
            catch
            {
                if (Directory.Exists(stagedDir))
                {
                    try { Directory.Delete(stagedDir, recursive: true); } catch { }
                }
                throw;
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
            }
        }

        public static void ApplyUpdateAndRestart(string stagedDir)
        {
            string currentExe = Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "Futgol.Visualizer.exe");
            string installDir = Path.GetDirectoryName(currentExe) ?? AppContext.BaseDirectory;
            string stagedExe = Path.Combine(stagedDir, "Futgol.Visualizer.exe");

            if (!File.Exists(stagedExe) || new FileInfo(stagedExe).Length < MinBundleBytes)
                throw new InvalidOperationException("Staged update executable is missing or invalid.");

            string updatesRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Futgol", "Updates");
            Directory.CreateDirectory(updatesRoot);

            string scriptPath = Path.Combine(updatesRoot, "apply_update.ps1");
            int currentPid = Environment.ProcessId;

            string escStaged = stagedDir.Replace("'", "''");
            string escInstall = installDir.Replace("'", "''");
            string escExe = currentExe.Replace("'", "''");

            string scriptContent = $@"param()
$ErrorActionPreference = 'SilentlyContinue'
try {{ Wait-Process -Id {currentPid} -Timeout 5 -ErrorAction SilentlyContinue }} catch {{}}
try {{
    $proc = Get-Process -Id {currentPid} -ErrorAction SilentlyContinue
    if ($proc) {{ Stop-Process -Id {currentPid} -Force -ErrorAction SilentlyContinue }}
}} catch {{}}
Start-Sleep -Milliseconds 400

$staged = '{escStaged}'
$installDir = '{escInstall}'
$dstExe = '{escExe}'
$bakExe = ""$dstExe.bak""
$minBytes = {MinBundleBytes}

if (Test-Path -LiteralPath (Join-Path $staged 'Futgol.Visualizer.exe')) {{
    if (Test-Path -LiteralPath $dstExe) {{
        try {{ Copy-Item -LiteralPath $dstExe -Destination $bakExe -Force }} catch {{}}
    }}

    $swapped = $false
    for ($attempt = 0; $attempt -lt 10; $attempt++) {{
        try {{
            Copy-Item -Path (Join-Path $staged '*') -Destination $installDir -Recurse -Force -ErrorAction Stop
            if ((Test-Path -LiteralPath $dstExe) -and ((Get-Item -LiteralPath $dstExe).Length -ge $minBytes)) {{
                $swapped = $true
                break
            }}
        }} catch {{
            Start-Sleep -Milliseconds 500
        }}
    }}

    if (-not $swapped) {{
        if (Test-Path -LiteralPath $bakExe) {{
            try {{
                Copy-Item -LiteralPath $bakExe -Destination $dstExe -Force
                Start-Process -FilePath $dstExe -WorkingDirectory $installDir
            }} catch {{}}
        }}
    }} else {{
        $launched = $false
        if (Test-Path -LiteralPath $dstExe) {{
            try {{
                $newProc = Start-Process -FilePath $dstExe -WorkingDirectory $installDir -PassThru -ErrorAction Stop
                if ($newProc -and -not $newProc.HasExited) {{
                    Start-Sleep -Seconds 3
                    if (-not $newProc.HasExited) {{
                        $launched = $true
                    }}
                }}
            }} catch {{}}
        }}

        if (-not $launched) {{
            if (Test-Path -LiteralPath $bakExe) {{
                try {{
                    Copy-Item -LiteralPath $bakExe -Destination $dstExe -Force
                    Start-Process -FilePath $dstExe -WorkingDirectory $installDir
                }} catch {{}}
            }}
        }} else {{
            try {{ Remove-Item -LiteralPath $bakExe -Force -ErrorAction SilentlyContinue }} catch {{}}
            try {{ Remove-Item -LiteralPath $staged -Recurse -Force -ErrorAction SilentlyContinue }} catch {{}}
        }}
    }}
}}
";

            File.WriteAllText(scriptPath, scriptContent, Encoding.UTF8);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            Process.Start(psi);
        }
    }
}
