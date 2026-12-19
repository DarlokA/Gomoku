using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.DiscountedWithShaping;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Общий хелпер тестов: игрок с подключённым обучающим плагином.
    /// Плагин берёт СЕТЬ и БУФЕР игрока (сид seed ^ 0x5EED из CreateFresh),
    /// гиперпараметры наследуются SyncFrom — та же конфигурация, что
    /// делает CLI-тренер (TrainingPluginFactory.AttachTo).
    ///
    /// Прямой путь обучения без плагина удалён: обучение идёт только
    /// через <see cref="IGamePlugin"/>, поэтому все обучающиеся прогоны
    /// тестов обязаны подключать плагин. Режим по умолчанию — прежний C
    /// (DiscountedWithShaping): эталонные константы сняты на нём.
    /// </summary>
    internal static class TrainingPlayerFactory
    {
        public static AiPlayer WithPlugin(AiPlayer ai)
        {
            ai.MovePlugin = new DiscountedWithShapingPlugin(
                ai.Network, criticalBuffer: ai.CriticalBuffer);
            return ai;
        }

        public static AiPlayer CreateWithPlugin(int seed)
            => WithPlugin(AiPlayer.CreateFresh(seed));
    }
}
