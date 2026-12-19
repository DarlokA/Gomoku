namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Обучающий контракт плагина: плагин умеет учиться по записи партии.
    ///
    /// Это ВТОРОЙ из двух интерфейсов API плагина:
    /// - <see cref="IGamePlugin"/> — игра (выбор хода);
    /// - <see cref="ITrainingPlugin"/> — обучение.
    ///
    /// Плагин, реализующий оба, при обучении использует и игру, и обучение:
    /// партии играются через <see cref="IGamePlugin.ChooseMove"/>, а
    /// завершённая партия передаётся сюда (<see cref="LearnFromGame"/>).
    /// Признак поддержки обучения для UI — <c>IGamePluginDescriptor.SupportsTraining</c>.
    ///
    /// <see cref="CriticalBuffer"/> — часть обучающего состояния, которую
    /// владеющая сторона обязана сохранять вместе с сетью: сериализация
    /// обращается к активному буферу через фасад AiPlayer.CriticalBuffer
    /// (буфер плагина, когда он подключён).
    ///
    /// <see cref="TrainingSettings"/> — гиперпараметры обучения плагина
    /// (режим целей, коррекция, lr, discount, веса). Плагин — их владелец:
    /// настройка обучения — это часть решения «чему и как учиться»,
    /// а не решения движка о правилах игры.
    /// </summary>
    public interface ITrainingPlugin
    {
        /// <summary>
        /// Постоянный буфер критичных семплов плагина — обучающее
        /// состояние, сохраняемое вместе с сетью.
        /// </summary>
        CriticalSampleBuffer CriticalBuffer { get; }

        /// <summary>
        /// Гиперпараметры и счётчики обучения этого плагина — поверхность
        /// настройки: выставить Mode/Correction/LearningRate/Discount сюда
        /// (или через фасад AiPlayer, который проксирует на активный плагин).
        /// </summary>
        GomokuGame.AI.Training.TrainingRunSettings TrainingSettings { get; }

        /// <summary>
        /// Обучение по полной нейтральной записи партии. Плагин сам
        /// решает, ЧЕМУ и КАК учиться: извлекает нужное из транскрипта,
        /// строит цели и кодировки, делает обучающие шаги.
        /// Возвращает средний loss за партию.
        /// </summary>
        double LearnFromGame(GameTranscript game);
    }
}