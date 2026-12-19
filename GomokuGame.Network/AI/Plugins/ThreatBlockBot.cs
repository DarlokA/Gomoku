using System;
using GomokuGame.AI.Training;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Правиловый бот (БЕЗ нейросети) на API <see cref="IGamePlugin"/>.
    ///
    /// Стратегия игры — контроль угроз:
    /// 1. Если есть ход, немедленно выигрывающий (замыкает линию WinLength) — играть его;
    /// 2. Иначе, если у противника есть немедленный выигрышный ход — блокировать его;
    /// 3. Иначе эвристически оценить все пустые клетки: для каждого из четырёх
    ///    направлений считается длина линии и число открытых концов, которые эта
    ///    клетка даёт каждой стороне (если бы она туда сыграла).
    ///    Оценка клетки = своя угроза + DefenseWeight × угроза противника.
    ///
    /// Бот детерминирован: одинаковое поле даёт одинаковый ход (обход построчно,
    /// равенства снимаются близостью к центру поля). Случайности нет, обучения нет:
    /// <see cref="LearnFromGame"/> возвращает 0, буфер критичных семплов и
    /// настройки обучения — пустые (бот не участвует в обучении сети).
    ///
    /// Назначение: эталонный соперник для оценки «натренированности» сети и
    /// кандидат в соперники человека при игре в Гомоку.
    /// </summary>
    public sealed class ThreatBlockBot : IGamePlugin
    {
        // Четыре основных направления: горизонталь, вертикаль, две диагонали.
        private static readonly (int Dx, int Dy)[] Directions =
        {
            (1, 0), (0, 1), (1, 1), (1, -1)
        };

        // Value завершающей победной линии. В фазе 3 недостижима: немедленные
        // победы и их блокировка обрабатываются фазами 1–2 до эвристики.
        private const double WinThreatValue = 1e9;

        /// <inheritdoc />
        public string Name => "ThreatBlockBot";

        /// <summary>Пустой буфер критичных семплов: бот не обучается.</summary>
        public CriticalSampleBuffer CriticalBuffer { get; } = new();

        /// <summary>Настройки обучения: у бота обучения нет (буфер пуст).</summary>
        public TrainingRunSettings TrainingSettings { get; }

        /// <summary>
        /// Вес обороны (блокировки угроз противника) относительно атаки.
        /// 1.0 — атака и оборона равнозначны; значение больше 1 смещает
        /// бота к блокировкам угроз противника.
        /// </summary>
        public double DefenseWeight { get; }

        public ThreatBlockBot(double defenseWeight = 1.0)
        {
            if (double.IsNaN(defenseWeight) || defenseWeight < 0)
                throw new ArgumentOutOfRangeException(nameof(defenseWeight),
                    "Вес обороны должен быть неотрицательным числом.");

            DefenseWeight = defenseWeight;
            TrainingSettings = new TrainingRunSettings { Buffer = CriticalBuffer };
        }

        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));
            if (field.EmptyCount == 0) return null;

            // Фаза 1: ход, немедленно выигрывающий партию.
            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty) continue;
                    if (CompletesLine(field, x, y, PlayfieldCell.Own))
                        return new PluginMove(x, y);
                }

            // Фаза 2: блокировка немедленного выигрыша противника.
            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty) continue;
                    if (CompletesLine(field, x, y, PlayfieldCell.Enemy))
                        return new PluginMove(x, y);
                }

            // Фаза 3: эвристическая оценка всех пустых клеток.
            PluginMove? best = null;
            double bestScore = double.NegativeInfinity;
            double bestCenterBias = double.NegativeInfinity;

            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty) continue;

                    double score = EvaluateCell(field, x, y);
                    double centerBias = CenterBias(field, x, y);

                    if (score > bestScore ||
                        (score == bestScore && centerBias > bestCenterBias))
                    {
                        bestScore = score;
                        bestCenterBias = centerBias;
                        best = new PluginMove(x, y);
                    }
                }

            return best;
        }

        /// <summary>Бот не обучается: loss 0, запись партии игнорируется.</summary>
        public double LearnFromGame(GameTranscript game) => 0.0;

        /// <summary>
        /// Поставит ли камень стороны (x, y) линию длиной не менее WinLength
        /// в одном из четырёх направлений?
        /// </summary>
        private static bool CompletesLine(Playfield field, int x, int y, PlayfieldCell side)
        {
            foreach (var (dx, dy) in Directions)
                if (LineInfo(field, x, y, dx, dy, side).Line >= field.WinLength)
                    return true;
            return false;
        }

        /// <summary>
        /// Линия через (x, y) в направлении (dx, dy), если туда встанет камень
        /// стороны side: длина (непрерывные камни по обе стороны + 1) и число
        /// открытых концов (пустых клеток за пределами линии).
        /// </summary>
        private static (int Line, int OpenEnds) LineInfo(
            Playfield field, int x, int y, int dx, int dy, PlayfieldCell side)
        {
            int count = 0;

            // В сторону +d: непрерывные камни стороны.
            int cx = x + dx, cy = y + dy;
            while (InBounds(field, cx, cy) && field.CellAt(cx, cy) == side)
            {
                count++;
                cx += dx;
                cy += dy;
            }
            bool plusOpen = InBounds(field, cx, cy)
                && field.CellAt(cx, cy) == PlayfieldCell.Empty;

            // В сторону -d: непрерывные камни стороны.
            cx = x - dx;
            cy = y - dy;
            while (InBounds(field, cx, cy) && field.CellAt(cx, cy) == side)
            {
                count++;
                cx -= dx;
                cy -= dy;
            }
            bool minusOpen = InBounds(field, cx, cy)
                && field.CellAt(cx, cy) == PlayfieldCell.Empty;

            return (count + 1, (plusOpen ? 1 : 0) + (minusOpen ? 1 : 0));
        }

        /// <summary>
        /// Эвристическая ценность клетки: сумма угроз обеих сторон по всем
        /// четырём направлениям. Ценность угрозы экспоненциально растёт с
        /// длиной линии; открытая линия опаснее закрытой; мёртвая линия
        /// (ни одного открытого конца) почти не имеет будущего.
        /// </summary>
        private double EvaluateCell(Playfield field, int x, int y)
        {
            double attack = 0.0;
            double defense = 0.0;

            foreach (var (dx, dy) in Directions)
            {
                var (ownLine, ownOpen) =
                    LineInfo(field, x, y, dx, dy, PlayfieldCell.Own);
                var (enemyLine, enemyOpen) =
                    LineInfo(field, x, y, dx, dy, PlayfieldCell.Enemy);

                attack += ThreatValue(ownLine, ownOpen, field.WinLength);
                defense += ThreatValue(enemyLine, enemyOpen, field.WinLength);
            }

            return attack + DefenseWeight * defense;
        }

        /// <summary>
        /// Ценность линии длины <paramref name="line"/> с
        /// <paramref name="openEnds"/> открытыми концами.
        /// </summary>
        private static double ThreatValue(int line, int openEnds, int winLength)
        {
            if (line >= winLength) return WinThreatValue;

            // Мёртвая линия: ни одного открытого конца — развития нет.
            if (openEnds == 0) return line * 0.1;

            double value = Math.Pow(10.0, line);
            if (openEnds == 2) value *= 3.0; // открытая линия опаснее закрытой
            return value;
        }

        /// <summary>
        /// Тай-брейк: чем ближе клетка к центру поля, тем выше приоритет.
        /// </summary>
        private static double CenterBias(Playfield field, int x, int y)
        {
            double cx = (field.Width - 1) / 2.0;
            double cy = (field.Height - 1) / 2.0;
            double dx = x - cx;
            double dy = y - cy;
            return -(dx * dx + dy * dy);
        }

        private static bool InBounds(Playfield field, int x, int y) =>
            (uint)x < (uint)field.Width && (uint)y < (uint)field.Height;
    }
}