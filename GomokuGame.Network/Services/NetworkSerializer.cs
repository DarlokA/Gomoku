using GomokuGame.AI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using static GomokuGame.AI.AiPlayer;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Services
{
    public static class NetworkSerializer
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = false, // веса много места занимают, без отступов компактнее
            Converters = { new JsonStringEnumConverter() }
        };

        public static void Save(AiPlayer player, string path)
        {
            var json = ToJson(player);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
        }

        /// <summary>
        /// Сериализует игрока (сеть, настройки, статистику, буфер и подключённый плагин)
        /// в JSON-строку в памяти. Используется <see cref="AiPlayer.Clone"/> и файлом.
        /// </summary>
        public static string ToJson(AiPlayer player)
        {
            var dto = ToDto(player.Network);
            dto.Mode = player.Mode.ToString();
            dto.Correction = player.Correction.ToString();
            dto.Topology = SingleNetworkFactory.Format(player.Topology);
            dto.LearningRate = player.LearningRate;
            dto.Discount = player.Discount;
            dto.AttackWeight = player.AttackWeight;
            dto.DefenseWeight = player.DefenseWeight;
            dto.Epsilon = player.Epsilon;
            dto.EpsilonMin = player.EpsilonMin;
            dto.EpsilonDecay = player.EpsilonDecay;
            dto.UseRotatingEvaluation = player.UseRotatingEvaluation;
            dto.NetworkPath = player.NetworkPath;

            // Накопленная статистика по всем сессиям обучения — чтобы продолжение
            // "бесконечного" обучения не стартовало со статистикой с нуля.
            dto.TotalGamesPlayed = player.TotalGamesPlayed;
            dto.TotalXWins = player.TotalXWins;
            dto.TotalOWins = player.TotalOWins;
            dto.TotalDraws = player.TotalDraws;
            dto.TotalMissedWins = player.TotalMissedWins;
            dto.TotalMoves = player.TotalMoves;
            dto.EpisodesTrained = player.EpisodesTrained;
            dto.LastAverageLoss = player.LastAverageLoss;
            dto.BestWinRate = player.BestWinRate;
            dto.RecentLossHistory = player.RecentLossHistory.ToArray();

            // Буфер критичных семплов — иначе он теряется при каждом
            // перезапуске обучения, и сеть заново ждёт, пока редкие критичные
            // позиции накопятся и закрепятся.
            // AiPlayer.CriticalBuffer — фасад АКТИВНОГО буфера обучения:
            // буфер обучающего плагина, когда он подключён, иначе собственный
            // буфер игрока. Сериализатор не знает, кому принадлежит буфер, —
            // формат файла от этого не зависит (обратимо).
            var buffer = player.CriticalBuffer;
            dto.CriticalSamples = buffer.Snapshot()
                .Select(s => new CriticalSampleDto
                {
                    States = s.States,
                    Target = s.Target,
                    Weight = s.Weight,
                    ConsecutiveGoodChecks = s.ConsecutiveGoodChecks,
                    AttemptsSinceAdded = s.AttemptsSinceAdded,
                    Key = s.Key
                })
                .ToArray();
            dto.CriticalLearnedSamplesCount = buffer.LearnedSamplesCount;
            dto.CriticalTotalAttemptsToLearn = buffer.TotalAttemptsToLearn;

            // Имя дескриптора плагина — чтобы Load/Clone восстановил плагин поверх
            // клонированной/загруженной сети и буфера (сам плагин в JSON не хранится).
            if (player.MovePlugin is IGamePlugin gamePlugin)
            {
                var descriptor = PluginLoader.LoadPlugins()
                    .FirstOrDefault(d => d.Owns(gamePlugin));
                if (descriptor != null)
                    dto.Plugin = descriptor.Name;
            }

            return JsonSerializer.Serialize(dto, Options);
        }

        public static AiPlayer? Load(string path)
        {
            if (!File.Exists(path)) return null;

            try
            {
                var json = File.ReadAllText(path);
                return FromJson(json);
            }
            catch (FormatException)
            {
                // Ошибку топологии нельзя превращать в сигнал
                // "создай новую сеть вместо сохранённой".
                throw;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Восстанавливает игрока из JSON-строки (файл или память). seed != null —
        /// детерминированный клон (AiPlayer.Clone): RNG игрока и подмесь буфера получают сид.
        /// </summary>
        public static AiPlayer? FromJson(string json, int? seed = null)
        {
            var dto = JsonSerializer.Deserialize<NetworkDto>(json, Options);
            if (dto == null) return null;

            var net = FromDto(dto);

            var topology = dto.Topology == null
                ? SingleNetworkFactory.DescribeGradeMainNetwork(net)
                : TopologyParser.Parse(dto.Topology);

            var player = new AiPlayer(
                net,
                seed.HasValue ? new Random(seed.Value) : null,
                topology);

            // Настройки и гиперпараметры восстанавливаем ДО подключения плагина:
            // сеттер AiPlayer.MovePlugin (SyncFrom) переносит их в TrainingSettings плагина.
            if (Enum.TryParse<LearningMode>(dto.Mode, out var mode))
                player.Mode = mode;
            if (!string.IsNullOrEmpty(dto.Correction)
                && Enum.TryParse<CorrectionMode>(dto.Correction, out var correction))
                player.Correction = correction;
            player.LearningRate = dto.LearningRate;
            player.Discount = dto.Discount;
            player.AttackWeight = dto.AttackWeight;
            player.DefenseWeight = dto.DefenseWeight;
            player.Epsilon = dto.Epsilon;
            player.EpsilonMin = dto.EpsilonMin;
            player.EpsilonDecay = dto.EpsilonDecay;
            player.UseRotatingEvaluation = dto.UseRotatingEvaluation;
            player.NetworkPath = dto.NetworkPath;

            // Накопленная статистика (у старых файлов без этих полей
            // System.Text.Json подставит значения по умолчанию — 0 / пустой массив).
            player.TotalGamesPlayed = dto.TotalGamesPlayed;
            player.TotalXWins = dto.TotalXWins;
            player.TotalOWins = dto.TotalOWins;
            player.TotalDraws = dto.TotalDraws;
            player.TotalMissedWins = dto.TotalMissedWins;
            player.TotalMoves = dto.TotalMoves;
            player.EpisodesTrained = dto.EpisodesTrained;
            player.LastAverageLoss = dto.LastAverageLoss;
            player.BestWinRate = dto.BestWinRate;
            player.RecentLossHistory = dto.RecentLossHistory?.ToList() ?? new List<double>();

            // Буфер критичных семплов: у старых файлов без этих полей
            // dto.CriticalSamples пуст — буфер просто стартует пустым, как раньше.
            var restoredSamples = (dto.CriticalSamples ?? Array.Empty<CriticalSampleDto>())
                .Select(d => new CriticalSample(d.States, d.Target, d.Weight, d.Key)
                {
                    ConsecutiveGoodChecks = d.ConsecutiveGoodChecks,
                    AttemptsSinceAdded = d.AttemptsSinceAdded
                });
            player.CriticalBuffer.RestoreState(
                restoredSamples,
                dto.CriticalLearnedSamplesCount,
                dto.CriticalTotalAttemptsToLearn);

            // Плагин: имя дескриптора из JSON → дескриптор создаёт плагин поверх этой
            // сети и этого буфера. Настройки обучения плагин получает через SyncFrom выше.
            if (!string.IsNullOrWhiteSpace(dto.Plugin))
            {
                var descriptor = PluginLoader.FindPlugin(dto.Plugin!);
                if (descriptor != null)
                {
                    var plugin = descriptor.CreateTrainingPlugin(
                        player.Network,
                        player.UseRotatingEvaluation,
                        player.CriticalBuffer);
                    if (plugin != null)
                        player.MovePlugin = plugin;
                }
            }

            // Детерминированный клон: сид подмеси буфера (как AiPlayer.CreateFresh/Clone).
            if (seed.HasValue)
                player.CriticalBuffer.Reseed(unchecked(seed.Value ^ 0x5EED));

            return player;
        }

        // ----- DTO -----

        private class NetworkDto
        {
            public string? Topology { get; set; }
            public int Version { get; set; } = 3;   // подняли версию
            public int InputSize { get; set; }
            public string Mode { get; set; } = "DiscountedWithShaping";
            public string? Correction { get; set; } = "Full";

            // Гиперпараметры обучения и ε-greedy (Clone переносит их вместе с сетью).
            public double LearningRate { get; set; } = 0.01;
            public double Discount { get; set; } = 0.9;
            public double AttackWeight { get; set; } = 0.4;
            public double DefenseWeight { get; set; } = 0.6;
            public double Epsilon { get; set; } = 0.3;
            public double EpsilonMin { get; set; } = 0.02;
            public double EpsilonDecay { get; set; } = 0.995;
            public bool UseRotatingEvaluation { get; set; }

            public string? NetworkPath { get; set; }

            /// <summary>Имя дескриптора плагина (PluginLoader.FindPlugin), если плагин подключён.</summary>
            public string? Plugin { get; set; }

            public LayerDto[] Layers { get; set; } = Array.Empty<LayerDto>();

            // ----- Накопленная статистика обучения -----
            public long TotalGamesPlayed { get; set; }
            public long TotalXWins { get; set; }
            public long TotalOWins { get; set; }
            public long TotalDraws { get; set; }
            public long TotalMissedWins { get; set; }
            public long TotalMoves { get; set; }
            public int EpisodesTrained { get; set; }
            public double LastAverageLoss { get; set; }
            public double BestWinRate { get; set; }
            public double[] RecentLossHistory { get; set; } = Array.Empty<double>();

            // ----- Буфер критичных семплов (новое) -----
            public CriticalSampleDto[] CriticalSamples { get; set; } = Array.Empty<CriticalSampleDto>();
            public int CriticalLearnedSamplesCount { get; set; }
            public long CriticalTotalAttemptsToLearn { get; set; }
        }

        private class LayerDto
        {
            public int InputSize { get; set; }
            public int OutputSize { get; set; }
            public string Activation { get; set; } = "ReLU";
            public double[][] W { get; set; } = Array.Empty<double[]>();
            public double[] B { get; set; } = Array.Empty<double>();
        }

        /// <summary>
        /// Один критичный семпл буфера — состояние уже размножено во всех 4 симметриях,
        /// сохраняется как есть, без пересчёта при загрузке.
        /// </summary>
        private class CriticalSampleDto
        {
            public double[][] States { get; set; } = Array.Empty<double[]>();
            public double Target { get; set; }
            public double Weight { get; set; }
            public int ConsecutiveGoodChecks { get; set; }
            public int AttemptsSinceAdded { get; set; }
            public long Key { get; set; }
        }

        // ----- Преобразования -----

        private static NetworkDto ToDto(NeuralNetwork net)
        {
            var layers = new LayerDto[net.LayerCount];
            for (int i = 0; i < net.LayerCount; i++)
            {
                var layer = net.GetLayer(i);
                layers[i] = new LayerDto
                {
                    InputSize = layer.InputSize,
                    OutputSize = layer.OutputSize,
                    Activation = layer.Act.ToString(),
                    W = layer.W,
                    B = layer.B
                };
            }

            return new NetworkDto
            {
                Version = 3,
                InputSize = net.InputSize,
                Layers = layers
            };
        }

        private static NeuralNetwork FromDto(NetworkDto dto)
        {
            var rng = new Random(0);
            var layers = new Layer[dto.Layers.Length];

            for (int i = 0; i < dto.Layers.Length; i++)
            {
                var l = dto.Layers[i];
                var activation = Enum.Parse<ActivationType>(l.Activation);

                var layer = new Layer(l.InputSize, l.OutputSize, activation, rng);

                for (int r = 0; r < l.OutputSize; r++)
                {
                    Array.Copy(l.W[r], layer.W[r], l.InputSize);
                }
                Array.Copy(l.B, layer.B, l.OutputSize);

                layers[i] = layer;
            }

            return new NeuralNetwork(layers);
        }
    }
}