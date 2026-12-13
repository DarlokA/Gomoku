namespace GomokuGame.Models
{
    /// <summary>
    /// Состояние клетки. Значения подобраны так, чтобы быть «понятными» для сети:
    /// 0 — свободно, 1 — свой (Own), -1 — чужой (Enemy).
    /// </summary>
    public enum CellState
    {
        /// <summary>Чужая фишка — код -1.</summary>
        Enemy = -1,

        /// <summary>Свободная клетка — код 0.</summary>
        Empty = 0,

        /// <summary>Своя фишка — код 1.</summary>
        Own = 1
    }
}
