using GomokuGame.AI;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Подключение обучающего плагина к игроку CLI-тренера.
    ///
    /// Плагин получает СЕТЬ ИГРОКА (обучение двигает те же веса) и ЕГО БУФЕР
    /// критичных семплов — тот уже сидирован в CreateFresh (seed ^ 0x5EED)
    /// или заполнен из файла сети при продолжении, поэтому порядок подмеси
    /// TrainMix совпадает с прежним прямым путём бит-в-бит.
    ///
    /// Гиперпараметры обучения (Mode/Correction/lr/Discount) и счётчики
    /// эпизодов игрок-фасад переносит в плагин сам при назначении MovePlugin
    /// (см. AiPlayer.MovePlugin): прямой путь остаётся эталоном, а игрок —
    /// точкой настройки для глаз оператора (печать, статистика).
    /// </summary>
    internal static class TrainingPluginFactory
    {
        /// <summary>
        /// Создаёт GradeMainNetworkPlugin поверх сети игрока и подключает его
        /// как плагин выбора хода и обучения. Вызывать ПОСЛЕ установки
        /// гиперпараметров на игроке (LearningRate/Mode/Correction):
        /// при назначении MovePlugin плагин унаследует эти значения.
        /// </summary>
        public static GradeMainNetworkPlugin AttachTo(AiPlayer ai)
        {
            var plugin = new GradeMainNetworkPlugin(
                ai.Network,
                useRotatingEvaluation: ai.UseRotatingEvaluation,
                criticalBuffer: ai.CriticalBuffer);

            // SyncFrom делает сеттер AiPlayer.MovePlugin — здесь достаточно
            // просто подключить плагин.
            ai.MovePlugin = plugin;
            return plugin;
        }
    }
}
