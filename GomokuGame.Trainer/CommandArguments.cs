using static GomokuGame.AI.AiPlayer;
using GomokuGame.AI.Configuration;
using GomokuGame.Models;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Соперник для алгоритма opponent (ключи opponent:, opponentnetwork:,
    /// side:): тренировка learner против плагина — бота (без сети) или
    /// сети другого плагина.
    /// </summary>
    internal struct OpponentArguments
    {
        /// <summary>Имя плагина-соперника (ключ opponent:).</summary>
        public string PluginName { get; set; }

        /// <summary>Имя сети внутри плагина (ключ opponentnetwork:); пусто — по умолчанию.</summary>
        public string NetworkName { get; set; }

        /// <summary>За какую сторону играет обучаемая сеть (ключ side: X|O).</summary>
        public CellState LearnerPlays { get; set; }
    }

    internal struct TrainingArguments
    {
        public GameSettings Game { get; set; }
        public string Algorithm { get; set; }
        public string SaveName { get; set; }
        public int Chunk { get; set; }

        /// <summary>
        /// Как часто печатать прогресс внутри чанка, в партиях (ключ
        /// <c>progress:</c>). 0 — печатать только итог чанка.
        /// </summary>
        public int ProgressEvery { get; set; }

        public int Seed { get; set; }

        public NetworkTopology Topology { get; set; }

        /// <summary>true, если topology задана явно (ключ topology: или файл настроек).</summary>
        public bool TopologyExplicit { get; set; }

        /// <summary>Имя плагина обучения (ключ plugin:), задаёт режим/цель обучения.</summary>
        public string Plugin { get; set; }

        /// <summary>Соперник для алгоритма opponent (ключи opponent:/side:).</summary>
        public OpponentArguments? Opponent { get; set; }

        public GradientTrainingArguments Gradient { get; set; }
        public GeneticTrainingArguments Genetic { get; set; }
    }

    internal struct GradientTrainingArguments
    {
        public int Games { get; set; }
        public double LearningRate { get; set; }
        public double Epsilon { get; set; }

        public bool DecayExplicit { get; set; }
        public double Decay { get; set; }
        public double DecayTargetFraction { get; set; }

        public bool ShowDemo { get; set; }
        public CorrectionMode Correction { get; set; }
        public double Discount { get; set; }

        /// <summary>true, если discount задан явно (ключ discount: или файл настроек).</summary>
        public bool DiscountExplicit { get; set; }
        public double AttackWeight { get; set; }
        public double DefenseWeight { get; set; }

        /// <summary>Цель на ходе соперника для плагина H (ключ opponentmovevalue:).</summary>
        public double OpponentMoveValue { get; set; }
        public LeagueTrainingSettings League { get; set; }
    }

    internal struct GeneticTrainingArguments
    {
        public int Population { get; set; }
        public int EliteCount { get; set; }
        public double MutationSigma { get; set; }
        public int GamesPerPair { get; set; }
        public int MaxCycles { get; set; }
    }

    internal struct MatchArguments
    {
        public GameSettings Game { get; set; }
        public int Games { get; set; }
        public string FileX { get; set; }
        public string FileO { get; set; }
    }

    internal struct MatchLogArguments
    {
        public GameSettings Game { get; set; }
        public string FileX { get; set; }
        public string FileO { get; set; }
        public string? LogFile { get; set; }
        public double Epsilon { get; set; }
    }
}