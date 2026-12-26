namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Параметры одного прогона обучения за партию (<see cref="GameLearningRunner"/>).
    ///
    /// Владелец гиперпараметров обучения: плагин (<see cref="IGamePlugin"/>),
    /// подключённый к игроку, или тестовый прогон прямого цикла.
    /// </summary>
    public sealed class TrainingRunSettings
    {
        /// <summary>
        /// Цель обучения, заданная плагином-режимом. Если задана — имеет
        /// приоритет над <see cref="Mode"/>: режим плагина фиксирован и
        /// не переключается настройками игрока/JSON.
        /// </summary>
        public ITrainingTarget? Target { get; set; }

        public AiPlayer.LearningMode Mode { get; set; } = AiPlayer.LearningMode.DiscountedWithShaping;

        public AiPlayer.CorrectionMode Correction { get; set; } = AiPlayer.CorrectionMode.Full;

        public double LearningRate { get; set; } = 0.01;

        public double Discount { get; set; } = 0.9;

        public double AttackWeight { get; set; } = 0.4;   // α

        public double DefenseWeight { get; set; } = 0.6;  // β

        /// <summary>
        /// Цель обучения на ходе победителя (плагин H): последний ход победителя
        /// получает эту оценку (по умолчанию 1.0), первый — 0.5 (NeutralValue).
        /// </summary>
        public double WinnerMoveValue { get; set; } = 1.0;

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
        /// точки настройки для оператора. Используется при подключении
        /// обучающего плагина: плагин наследует то, что выставлено на игроке
        /// до подключения (см. сеттер AiPlayer.MovePlugin).
        /// </summary>
        public void SyncFrom(AiPlayer player)
        {
            Mode = player.Mode;
            Correction = player.Correction;
            LearningRate = player.LearningRate;
            Discount = player.Discount;
            AttackWeight = player.AttackWeight;
            DefenseWeight = player.DefenseWeight;
            WinnerMoveValue = player.WinnerMoveValue;
            EpisodesTrained = player.EpisodesTrained;
            LastAverageLoss = player.LastAverageLoss;
        }
    }
}
