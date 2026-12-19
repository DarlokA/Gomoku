using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Минимальный <see cref="IGamePlugin"/> БЕЗ нейросети — инструмент
    /// проверки текущего API: способен ли движок провести партию плагина,
    /// у которого свой способ обучения, не завязанный на GradeMain.
    ///
    /// Ход: детерминированно первая свободная клетка (обход поля построчно:
    /// сначала строка Y, внутри строки — столбец X). Никакой сети и кодировки.
    ///
    /// Обучение: собственная таблица, которую плагин ведёт ТОЛЬКО по
    /// нейтральной записи партии (<see cref="GameTranscript"/>): фактические
    /// ходы обеих сторон в порядке их игры + итог партии. Плагин НЕ трогает
    /// кодировку, оценки сети и обучающие семплы/target/lr GradeMain.
    /// </summary>
    public sealed class FirstFreeCellPlugin : IGamePlugin, ITrainingPlugin
    {
        // Собственная таблица обучения: сколько раз клетка реально сыграна.
        private readonly Dictionary<(int X, int Y), int> _cellVisitCounts = new();

        // Ходы, полученные из записей партии, в порядке записи — для проверки,
        // что плагин видит фактические ходы обеих сторон в верном порядке.
        private readonly List<RecordedMove> _recordedMoves = new();

        public string Name => "FirstFreeCell";

        // Буфер и настройки плагин владеет сам — без сети и без GradeMain.
        public CriticalSampleBuffer CriticalBuffer { get; } = new();

        public TrainingRunSettings TrainingSettings { get; }

        public FirstFreeCellPlugin()
        {
            TrainingSettings = new TrainingRunSettings { Buffer = CriticalBuffer };
        }

        /// <summary>Ходы, полученные плагином из записей партии, в порядке записи.</summary>
        public IReadOnlyList<RecordedMove> RecordedMoves => _recordedMoves;

        /// <summary>Исход последней обученной партии (X/O или Empty — ничья).</summary>
        public CellState LastWinner { get; private set; } = CellState.Empty;

        /// <summary>Сколько партий плагин обучил (сколько раз вызвали LearnFromGame).</summary>
        public int GamesLearned { get; private set; }

        /// <summary>Сколько раз клетка реально встречалась в сыгранных ходах.</summary>
        public int VisitCount(int x, int y) =>
            _cellVisitCounts.TryGetValue((x, y), out int n) ? n : 0;

        public PluginMove? ChooseMove(Playfield field)
        {
            // Первая свободная клетка в детерминированном порядке обхода.
            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                    if (field.CellAt(x, y) == PlayfieldCell.Empty)
                        return new PluginMove(x, y); // X — столбец, Y — строка

            return null; // поле заполнено
        }

        public double LearnFromGame(GameTranscript game)
        {
            LastWinner = game.Winner;
            GamesLearned++;

            foreach (var move in game.Moves)
            {
                _recordedMoves.Add(new RecordedMove(move.Player, move.X, move.Y));

                var key = (move.X, move.Y);
                _cellVisitCounts[key] =
                    _cellVisitCounts.TryGetValue(key, out int n) ? n + 1 : 1;
            }

            // Сетевого loss у этого плагина нет — движку возвращаем 0.
            return 0.0;
        }
    }

    /// <summary>Один ход, который плагин извлёк из записи партии.</summary>
    public readonly struct RecordedMove
    {
        public RecordedMove(CellState player, int x, int y)
        {
            Player = player;
            X = x;
            Y = y;
        }

        public CellState Player { get; }
        public int X { get; }
        public int Y { get; }

        public override string ToString() => $"{Player}@(X={X},Y={Y})";
    }
}
