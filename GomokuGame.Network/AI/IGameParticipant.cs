using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.AI
{
    /// <summary>
    /// Минимальный участник self-play партии (<see cref="GameSession.PlayOneGame"/>).
    ///
    /// Граница отделена от <see cref="AiPlayer"/>, чтобы к тому же игровому
    /// циклу можно было подключить участника без нейросети: движку нужны
    /// ровно четыре вещи —
    /// - выбрать ход по доске и стороне (<see cref="ChooseMove"/>);
    /// - узнать, был ли последний ход случайным (ε-greedy) —
    ///   <see cref="LastMoveWasRandom"/>;
    /// - принять завершённую нейтральную запись партии
    ///   (<see cref="LearnFromTranscript"/>) — даже если в ней нет ни одного
    ///   обучающего семпла GradeMain;
    /// - сбросить состояние перед новой партией (<see cref="ResetForNewGame"/>).
    ///
    /// Проверка легальности хода, применение хода и определение исхода —
    /// забота движка (GameSession), не участника.
    ///
    /// Существующий <see cref="AiPlayer"/> реализует этот контракт и сохраняет
    /// прежний сетевой путь обучения; обучающая обвязка GradeMain
    /// (SelfPlayRecorder, коррекции, гейт по семплам) остаётся частью
    /// прежнего пути и к участникам вне AiPlayer не применяется.
    /// </summary>
    public interface IGameParticipant
    {
        /// <summary>
        /// Выбрать ход: координаты (Row, Col) или null, если ходить нечем.
        /// Доска участнику не принадлежит — движок сам применяет ход.
        /// </summary>
        (int Row, int Col)? ChooseMove(GameBoard board, CellState me);

        /// <summary>
        /// true, если последний <see cref="ChooseMove"/> вернул случайный ход
        /// (ε-greedy). Движок записывает такой ход в транскрипт без семпла.
        /// </summary>
        bool LastMoveWasRandom { get; }

        /// <summary>
        /// Обучение по завершённой нейтральной записи партии.
        /// Участник сам решает, ЧЕМУ и КАК учиться; партия передаётся
        /// безусловно, независимо от наличия обучающих семплов.
        /// Возвращает средний loss за партию.
        /// </summary>
        double LearnFromTranscript(GameTranscript game);

        /// <summary>Сброс состояния перед новой партией.</summary>
        void ResetForNewGame();

        /// <summary>
        /// Наблюдение сыгранного хода в ходе партии (онлайн-обучение).
        /// По умолчанию — пусто; AiPlayer и GamePluginParticipant передают
        /// ход обучающему плагину (<see cref="ITrainingPlugin.ObserveMove"/>).
        /// </summary>
        void ObserveMove(TranscriptMove move) { }
    }
}
