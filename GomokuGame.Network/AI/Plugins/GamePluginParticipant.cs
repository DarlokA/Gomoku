using GomokuGame.Models;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Адаптер <see cref="IGamePlugin"/> → <see cref="IGameParticipant"/>:
    /// подключает плагин (в том числе без нейросети) к игровому циклу
    /// <see cref="GameSession.PlayOneGame(IGameParticipant,IGameParticipant,int,int)"/>
    /// без AiPlayer и без обвязки GradeMain.
    ///
    /// Плагин видит только поле только для чтения и транскрипт партии:
    /// - ход выбирает плагин (<see cref="IMovePlugin.ChooseMove"/>);
    /// - случайных ходов у адаптера нет (ε-greedy живёт в AiPlayer);
    /// - завершённая партия передаётся плагину безусловно
    ///   (<see cref="ITrainingPlugin.LearnFromGame"/>), даже без единого
    ///   Sample — если плагин умеет учиться; правиловый бот (только
    ///   <see cref="IGamePlugin"/>) обучение не поддерживает — loss 0;
    /// - сброс перед партией — на совести плагина (по умолчанию ничего).
    /// </summary>
    public sealed class GamePluginParticipant : IGameParticipant
    {
        private readonly IGamePlugin _plugin;

        public GamePluginParticipant(IGamePlugin plugin)
        {
            _plugin = plugin;
        }

        /// <summary>Подключённый плагин.</summary>
        public IGamePlugin Plugin => _plugin;

        public bool LastMoveWasRandom => false; // ε-greedy здесь нет

        public (int Row, int Col)? ChooseMove(GameBoard board, CellState me)
        {
            var move = _plugin.ChooseMove(Playfield.From(board, me));
            if (move == null) return null;

            // Контракт плагина: X — столбец, Y — строка.
            return (move.Value.Y, move.Value.X);
        }

        public double LearnFromTranscript(GameTranscript game) =>
            _plugin is ITrainingPlugin trainingPlugin
                ? trainingPlugin.LearnFromGame(game)
                : 0.0;

        public void ResetForNewGame()
        {
            // Состояние плагина — часть его обучающего решения; сброса нет.
        }

        /// <summary>Онлайн-обучение: ход передаётся обучающему плагину.</summary>
        public void ObserveMove(TranscriptMove move)
        {
            if (_plugin is ITrainingPlugin trainingPlugin)
                trainingPlugin.ObserveMove(move);
        }
    }
}