namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Необязательный интерфейс плагина-игрока: плагин сам сообщает сетевую оценку
    /// выбранного хода (последний <see cref="IMovePlugin.ChooseMove"/>), если его
    /// сеть не GradeMain-формата «один выход» (например, Q-сеть плагина G).
    /// Движок берёт значение отсюда вместо собственного пересчёта GradeMain-оценки.
    /// </summary>
    public interface IMoveValueSource
    {
        /// <summary>Оценка сети для хода, выбранного последним вызовом ChooseMove.</summary>
        double LastMoveValue { get; }
    }
}
