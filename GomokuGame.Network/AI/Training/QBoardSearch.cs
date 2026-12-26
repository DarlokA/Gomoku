using System;
using System.Collections.Generic;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Поиск лучшего хода Q-сетью на поле произвольного размера.
    ///
    /// Сеть имеет вход/выход окна 9×9. Поле 9×9 оценивается одним проходом сети
    /// (как раньше — бит-в-бит). Поле большего размера обходится окнами 9×9:
    /// каждая свободная клетка оценивается окном, центрированным на ней (с
    /// прижатием к границам поля), одинаковые окна считаются один раз.
    /// Поле меньше 9×9 дополняется стеной (клетки вне поля — «чужие»).
    ///
    /// Выбор хода: обход поля row-major (y — строка, x — столбец), занятые
    /// клетки маскируются, берётся строгий argmax (при равенстве — первая
    /// клетка обхода). Null — свободных клеток нет.
    /// </summary>
    public static class QBoardSearch
    {
        public static (PluginMove Move, double Value)? ChooseMove(
            NeuralNetwork network,
            Playfield field)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            if (field == null) throw new ArgumentNullException(nameof(field));

            int width = field.Width;
            int height = field.Height;

            // Выходы сети по окнам (ключ — верхний левый угол окна).
            var windows = new Dictionary<(int OriginX, int OriginY), double[]>();

            PluginMove? best = null;
            double bestValue = double.NegativeInfinity;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty)
                        continue;

                    var origin = QBoardEncoder.WindowOrigin(x, y, width, height);

                    if (!windows.TryGetValue(origin, out var output))
                    {
                        output = network.ForwardStateless(
                            QBoardEncoder.EncodeWindow(field, origin.OriginX, origin.OriginY));
                        windows[origin] = output;
                    }

                    double q = output[QBoardEncoder.WindowCellIndex(
                        x, y, origin.OriginX, origin.OriginY)];

                    if (q > bestValue)
                    {
                        bestValue = q;
                        best = new PluginMove(x, y);
                    }
                }
            }

            return best == null ? null : (best.Value, bestValue);
        }
    }
}
