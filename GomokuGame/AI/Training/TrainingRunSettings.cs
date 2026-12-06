namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Параметры одного прогона обучения за партию (<see cref="GameLearningRunner"/>).
    ///
    /// Вынесены из AiPlayer, чтобы общий цикл могли использовать и прежний
    /// прямой путь (обёртка над AiPlayer), и плагин, владеющий своими
    /// гиперпараметрами и своим буфером критичных семплов.
    /// </summary>
    public sealed class TrainingRunSettings
    {
        public AiPlayer.LearningMode Mode { get; set; } = AiPlayer.LearningMode.DiscountedWithShaping;

        public AiPlayer.CorrectionMode Correction { get; set; } = AiPlayer.CorrectionMode.Full;

        public double LearningRate { get; set; } = 0.01;

        public double Discount { get; set; } = 0.9;

        public double AttackWeight { get; set; } = 0.4;   // α

        public double DefenseWeight { get; set; } = 0.6;  // β

        /// <summary>Постоянный буфер критичных семплов этого прогона обучения.</summary>
        public required CriticalSampleBuffer Buffer { get; init; }

        /// <summary>
        /// Номер уже пройденного эпизода (0 до первой партии).
        /// Чётность задаёт порядок обхода ориентаций (reverseOrder).
        /// Runner увеличивает счётчик после каждой непустой партии.
        /// </summary>
        public int EpisodesTrained { get; set; }

        /// <summary>Средний loss последней непустой партии.</summary>
        public double LastAverageLoss { get; set; }

        /// <summary>
        /// Завершающий хук после каждой непустой партии (у AiPlayer — DecayEpsilon).
        /// Вызывается ровно на том же месте цикла, что и раньше.
        /// </summary>
        public System.Action? OnEpisodeCompleted { get; set; }

        /// <summary>
        /// Копирует гиперпараметры обучения и счётчики эпизодов из AiPlayer —
        /// прежнего владельца прямого пути. Используется при подключении
        /// обучающего плагина: цикл плагина обязан дать тот же результат,
        /// что и прямой путь с этими же параметрами (прямой путь — эталон).
        /// </summary>
        public void SyncFrom(AiPlayer player)
        {
            Mode = player.Mode;
            Correction = player.Correction;
            LearningRate = player.LearningRate;
            Discount = player.Discount;
            AttackWeight = player.AttackWeight;
            DefenseWeight = player.DefenseWeight;
            EpisodesTrained = player.EpisodesTrained;
            LastAverageLoss = player.LastAverageLoss;
        }
    }
}
