namespace Futgol.Engine.Logging
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using Futgol.Engine.AI;
    using Futgol.Engine.Entities;
    public class PlayerMindSnapshot
    {
        public int Tick { get; set; }
        public float TimeSeconds { get; set; }
        public int TeamId { get; set; }
        public int PlayerNumber { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public PlayerRole Role { get; set; }
        public string TacticalRole { get; set; } = string.Empty;
        public string PrimaryObjective { get; set; } = string.Empty;
        public string ThoughtMonologue { get; set; } = string.Empty;
        public float Confidence { get; set; }
        public List<MindOption> EvaluatedOptions { get; set; } = new();

        public string FormattedTime => $"{(int)(TimeSeconds / 60):D2}:{(TimeSeconds % 60):00.00}";

        public string ToFormattedString()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[{FormattedTime} | Tick {Tick:D5}] Team {TeamId} #{PlayerNumber} {PlayerName} ({Role} / {TacticalRole})");
            sb.AppendLine($"   -> OBJECTIVE: {PrimaryObjective.ToUpper()} (Confidence: {Confidence:P0})");
            sb.AppendLine($"   -> THOUGHT:   \"{ThoughtMonologue}\"");
            if (EvaluatedOptions.Count > 1)
            {
                sb.AppendLine("   -> CONSIDERED OPTIONS:");
                foreach (var opt in EvaluatedOptions)
                {
                    string status = opt.IsChosen ? "[CHOSEN]  " : "[REJECTED]";
                    sb.AppendLine($"      * {status} {opt.ActionName} | Score: {opt.UtilityScore:F2} | Risk: {opt.RiskLevel:P0} | {opt.Rationale}");
                }
            }
            return sb.ToString();
        }
    }

    public class PlayerMindTelemetry : IDisposable
    {
        public bool EnableMindLogging { get; set; } = false;
        public string MindLogPath { get; set; } = "logs/player_minds_match.log";

        private readonly PlayerMindSnapshot[] _ringBuffer = new PlayerMindSnapshot[200];
        private int _ringIndex = 0;
        private int _totalRecorded = 0;
        public int TotalRecorded => _totalRecorded;

        private StreamWriter? _streamWriter;
        private bool _headerWritten = false;
        private bool _failedOpen = false;

        public void RecordMind(int tick, float time, Player player, PlayerMind mind)
        {
            if (!EnableMindLogging) return;

            var snapshot = new PlayerMindSnapshot
            {
                Tick = tick,
                TimeSeconds = time,
                TeamId = player.TeamId,
                PlayerNumber = player.Number,
                PlayerName = player.Name,
                Role = player.Role,
                TacticalRole = mind.TacticalRoleDescription,
                PrimaryObjective = mind.PrimaryObjective,
                ThoughtMonologue = mind.ThoughtMonologue,
                Confidence = mind.DecisionConfidence,
                EvaluatedOptions = new List<MindOption>(mind.EvaluatedOptions)
            };

            _ringBuffer[_ringIndex] = snapshot;
            _ringIndex = (_ringIndex + 1) % _ringBuffer.Length;
            _totalRecorded++;

            EnsureWriter();
            _streamWriter?.WriteLine(snapshot.ToFormattedString());
        }

        private void EnsureWriter()
        {
            if (_streamWriter != null || _failedOpen) return;
            try
            {
                string dir = Path.GetDirectoryName(MindLogPath) ?? "";
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var fs = new FileStream(MindLogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 65536);
                _streamWriter = new StreamWriter(fs, Encoding.UTF8);
                if (!_headerWritten)
                {
                    _streamWriter.WriteLine("=========================================================================================");
                    _streamWriter.WriteLine(" FUTGOL 22-PLAYER TACTICAL MIND-READER LOG (STREAMED TELEMETRY)");
                    _streamWriter.WriteLine("=========================================================================================\n");
                    _headerWritten = true;
                }
            }
            catch (Exception ex)
            {
                _failedOpen = true;
                Console.Error.WriteLine($"[PlayerMindTelemetry Error] Failed to open '{MindLogPath}': {ex.Message}");
            }
        }

        public void FlushToFile(string? customPath = null)
        {
            if (string.IsNullOrEmpty(customPath) || string.Equals(customPath, MindLogPath, StringComparison.OrdinalIgnoreCase))
            {
                _streamWriter?.Flush();
                return;
            }

            _streamWriter?.Flush();
            if (File.Exists(MindLogPath))
            {
                try
                {
                    string? dir = Path.GetDirectoryName(customPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.Copy(MindLogPath, customPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[PlayerMindTelemetry Error] Failed copying log to '{customPath}': {ex.Message}");
                }
            }
        }

        public void Dispose()
        {
            _streamWriter?.Flush();
            _streamWriter?.Dispose();
            _streamWriter = null;
        }

        public void Clear()
        {
            _totalRecorded = 0;
            _ringIndex = 0;
            _streamWriter?.Dispose();
            _streamWriter = null;
            _headerWritten = false;
            _failedOpen = false;
        }
    }
}
