using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Подключение обучающего плагина к игроку CLI-тренера.
    ///
    /// Плагин выбирается по имени (ключ <c>plugin:&lt;Имя&gt;</c>) через
    /// <see cref="PluginLoader"/> и создаётся ПОВЕРХ сети игрока: обучение
    /// двигает те же веса, что загружены по <c>save:</c> и сохраняются в
    /// общий файл сети. Буфер критичных семплов — буфер игрока (сидирован
    /// в CreateFresh как seed ^ 0x5EED или заполнен из файла сети), поэтому
    /// порядок подмеси TrainMix совпадает с прежним путём бит-в-бит.
    ///
    /// Гиперпараметры обучения (Correction/lr/Discount/веса) и счётчики
    /// эпизодов игрок-фасад переносит в плагин сам при назначении MovePlugin
    /// (см. AiPlayer.MovePlugin). Режим обучения задаёт сам плагин своей
    /// целью (TrainingRunSettings.Target).
    /// </summary>
    internal static class TrainingPluginFactory
    {
        /// <summary>
        /// Создаёт плагин-режим по имени поверх сети игрока и подключает его
        /// как плагин выбора хода и обучения. Вызывать ПОСЛЕ установки
        /// гиперпараметров на игроке (LearningRate/Correction/...): при
        /// назначении MovePlugin плагин унаследует эти значения.
        /// </summary>
        public static IGamePlugin AttachTo(AiPlayer ai, string pluginName)
        {
            if (string.IsNullOrWhiteSpace(pluginName))
                throw new FormatException("Не задан плагин обучения (ключ plugin:<Имя>).");

            var descriptor = PluginLoader.FindPlugin(pluginName)
                ?? throw new FormatException(
                    $"Плагин обучения «{pluginName}» не найден. " +
                    $"Загружено: [{string.Join(", ", PluginLoader.LoadPlugins().Select(p => p.Name))}]. " +
                    string.Join(" | ", PluginLoader.LastErrors));

            var plugin = descriptor.CreateTrainingPlugin(
                ai.Network,
                ai.UseRotatingEvaluation,
                ai.CriticalBuffer)
                ?? throw new FormatException(
                    $"Плагин «{pluginName}» не поддерживает создание поверх сети.");

            if (plugin is not ITrainingPlugin trainingPlugin)
                throw new FormatException(
                    $"Плагин «{pluginName}» не поддерживает обучение (ITrainingPlugin).");

            // SyncFrom делает сеттер AiPlayer.MovePlugin — здесь достаточно
            // просто подключить плагин.
            ai.MovePlugin = plugin;
            return plugin;
        }
    }
}
