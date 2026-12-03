using System;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// УСТАРЕВШИЙ переходный контракт (шаг 4 рефакторинга): чистый API —
    /// <see cref="IGamePlugin"/> (ход + обучение по записи партии).
    ///
    /// Этот интерфейс добавлял к выбору хода обслуживание обучения через
    /// КАЖДЫЙ шаг движка: кодировку состояний (<see cref="EncodeState"/>),
    /// оценку (<see cref="EvaluateMove"/>), одиночный SGD-шаг
    /// (<see cref="TrainOnState"/>). Обучение партии по этим примитивам
    /// строил ДВИЖОК — именно от этой утечки уходим: теперь плагин учится
    /// сам, целиком, по <see cref="IGamePlugin.LearnFromGame"/>.
    ///
    /// Пока интерфейс нужен только обвязке выбора хода (AiPlayer.
    /// ChooseMoveViaPlugin/EncodeTrainingStates), где для бит-в-бит
    /// эквивалентности с прежним путём кодировки кандидатов и оценка
    /// выбранной клетки идут из плагина. После переноса этой обвязки
    /// интерфейс будет удалён.
    /// </summary>
    [Obsolete(
        "Используйте IGamePlugin: выбор хода + обучение по записи партии. " +
        "Этот интерфейс — переходная обвязка и будет удалён.")]
    public interface ITrainingMovePlugin : IGamePlugin
    {
        // CriticalBuffer и LearnFromGame(GameTranscript) — в IGamePlugin.

        /// <summary>
        /// Число обучающих кодировок одной клетки
        /// (GradeMain — 4 ориентации: горизонталь, вертикаль, диагонали).
        /// </summary>
        int TrainingStateCount { get; }

        /// <summary>
        /// Кодировка клетки (x — столбец, y — строка) как обучающего входа
        /// сети плагина для заданной ориентации 0..TrainingStateCount-1.
        /// Позиция кодируется СО СТОРОНЫ ХОДЯЩЕГО (Own — его фишки).
        /// </summary>
        double[] EncodeState(Playfield field, int x, int y, int orientation);

        /// <summary>
        /// Сетевая оценка хода в клетку (x — столбец, y — строка)
        /// с внутренней аргументацией плагина (например, TTA по ориентациям).
        /// Шкала — выход сети плагина.
        /// </summary>
        double EvaluateMove(Playfield field, int x, int y);

        /// <summary>
        /// Один SGD-шаг сети плагина на готовой кодировке (<see cref="EncodeState"/>):
        /// сдвиг выхода к цели target. Возвращает loss (MSE) до обновления весов.
        /// </summary>
        double TrainOnState(double[] state, double target, double learningRate);
    }
}
