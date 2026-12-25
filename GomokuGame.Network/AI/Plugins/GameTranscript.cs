using System.Collections.Generic;
using GomokuGame.Models;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Нейтральная запись партии — то, что движок знает об игре НЕЙТРАЛЬНО
    /// от схемы обучения: какие ходы реально были сыграны, кем и на каком поле,
    /// плюс правила-подсказки движка (критичность, пропущенная победа) как ДАННЫЕ.
    ///
    /// Контракт:
    /// - координаты: X — столбец, Y — строка, отсчёт от нуля;
    /// - <see cref="TranscriptMove.Field"/> — позиция ПОЛЕ ДО хода, закодированная
    ///   со стороны ходящего (свои/чужие), то есть запись воспроизводима
    ///   без знания правил движка;
    /// - в запись попадают ВСЕ сыгранные ходы, включая случайные (ε-greedy);
    /// - клетка, подставленная для обучения (форсированная коррекция), —
    ///   это <see cref="TranscriptMove.Sample"/>, а НЕ сыгранный ход.
    ///
    /// Запись ничего не предписывает: плагин волен использовать её целиком
    /// или игнорировать подсказки и строить свои цели обучения сам.
    /// </summary>
    public sealed class GameTranscript
    {
        private readonly List<TranscriptMove> _moves = new();

        /// <summary>Число столбцов поля.</summary>
        public int Width { get; }

        /// <summary>Число строк поля.</summary>
        public int Height { get; }

        /// <summary>Правило: длина победной линии.</summary>
        public int WinLength { get; }

        /// <summary>Итог партии: X, O или Empty (ничья). Заполняется в конце.</summary>
        public CellState Winner { get; private set; } = CellState.Empty;

        /// <summary>Сыгранные ходы в порядке их фактического выполнения.</summary>
        public IReadOnlyList<TranscriptMove> Moves => _moves;

        public GameTranscript(int width, int height, int winLength)
        {
            Width = width;
            Height = height;
            WinLength = winLength;
        }

        /// <summary>Записать реально сыгранный ход (вызывается движком по ходу партии).</summary>
        public void AddMove(TranscriptMove move) => _moves.Add(move);

        /// <summary>Зафиксировать итог партии.</summary>
        public void Complete(CellState winner) => Winner = winner;
    }

    /// <summary>Один сыгранный ход в записи партии.</summary>
    public sealed class TranscriptMove
    {
        /// <summary>Позиция поля ДО хода, со стороны того, кто ходил.</summary>
        public required Playfield Field { get; init; }

        /// <summary>Кто ходил (X или O).</summary>
        public required CellState Player { get; init; }

        /// <summary>Столбец реально сыгранного хода.</summary>
        public int X { get; init; }

        /// <summary>Строка реально сыгранного хода.</summary>
        public int Y { get; init; }

        /// <summary>
        /// Ход сделан ε-greedy случайно. В self-play такого семпла нет;
        /// в обучении против фиксированного соперника движок записывает
        /// и такому ходу семпл на общих основаниях (вес 1.0).
        /// </summary>
        public bool IsRandom { get; init; }

        /// <summary>Движок счёл, что на этом ходу пропущена победа/угроза.</summary>
        public bool MissedWin { get; init; }

        /// <summary>
        /// Что движок записал для обучения по этому ходу.
        /// Null у ходов не-обучающейся стороны (и у случайных ходов self-play).
        /// При форсированной коррекции клетка семпла отличается от сыгранной —
        /// это данные, а не сыгранный ход.
        /// </summary>
        public TranscriptSample? Sample { get; init; }

        /// <summary>Критичность сыгранной клетки (0..1) по правилам движка.</summary>
        public double PlayedCriticality { get; init; }

        /// <summary>
        /// Самая критичная клетка позиции на момент хода (подсказка движка).
        /// Null, если движок не нашёл такой.
        /// </summary>
        public TranscriptCell? MostCritical { get; init; }
    }

    /// <summary>Клетка поля в записи партии (X — столбец, Y — строка).</summary>
    public sealed class TranscriptCell
    {
        public required int X { get; init; }
        public required int Y { get; init; }

        /// <summary>Критичность клетки (0..1).</summary>
        public double Criticality { get; init; }
    }

    /// <summary>
    /// Обучающий семпл, который движок записал по этому ходу.
    /// Факт о прошлом шаге движка: плагин может его использовать,
    /// а может выводить свой собственный по подсказкам партии.
    /// </summary>
    public sealed class TranscriptSample
    {
        /// <summary>Столбец клетки, записанной для обучения.</summary>
        public required int X { get; init; }

        /// <summary>Строка клетки, записанной для обучения.</summary>
        public required int Y { get; init; }

        /// <summary>
        /// Оценка сети выбранного хода (y1_t) на момент выбора.
        /// 0, если оценка недоступна (случайный ход).
        /// </summary>
        public double NetworkValue { get; init; }

        /// <summary>Критичность сэмпла (0..1) по правилам движка.</summary>
        public double Criticality { get; init; }

        /// <summary>Вес семпла, который применил движок.</summary>
        public double Weight { get; init; }

        /// <summary>
        /// true, если записана подмена — клетка, которую следовало сыграть
        /// (выиграть/закрыть угрозу), а не фактический ход.
        /// </summary>
        public bool IsForcedCorrection { get; init; }

        /// <summary>true, если семпл попал в постоянный буфер критичных позиций.</summary>
        public bool IsCritical { get; init; }

        /// <summary>
        /// true, если ход выбран ε-greedy случайно: NetworkValue недоступно (0),
        /// такой ход не обучается, а bootstrap на нём обрывается.
        /// </summary>
        public bool IsRandom { get; init; }
    }
}
