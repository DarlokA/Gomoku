using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;
using System;
using System.Linq;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Создание соперника для алгоритма opponent (тренировка learner
    /// против другого плагина):
    /// - плагин без сетей (бот, например ThreatBlockBot) — экземпляр
    ///   плагина игры оборачивается в <see cref="GamePluginParticipant"/>;
    /// - плагин с сетями (например GradeMain-режим) — создаётся экземпляр
    ///   плагина поверх выбранной сети из хранилища плагина
    ///   (<c>Документы\My Games\GomokuGame\[Плагин]\[Сеть].json</c>).
    ///
    /// Соперник НЕ обучается: партия передаётся только learner
    /// (<see cref="GameSession.PlayOneGameAgainstFixed"/>), плагин-соперник
    /// лишь выбирает ходы за свою сторону.
    /// </summary>
    internal static class OpponentFactory
    {
        public static IGameParticipant Create(OpponentArguments arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments.PluginName))
                throw new FormatException("Не задан плагин соперника (ключ opponent:<Имя>).");

            if (!PluginNetworkStore.TryValidateName(
                    arguments.PluginName, out var pluginError, reservedNamesAllowed: true))
                throw new FormatException(
                    $"Имя плагина-соперника «{arguments.PluginName}» недопустимо: {pluginError}");

            if (!string.IsNullOrWhiteSpace(arguments.NetworkName)
                && !PluginNetworkStore.TryValidateName(arguments.NetworkName, out var networkError))
                throw new FormatException(
                    $"Имя сети соперника «{arguments.NetworkName}» недопустимо: {networkError}");

            var descriptor = PluginLoader.FindPlugin(arguments.PluginName)
                ?? throw new FormatException(
                    $"Плагин соперника «{arguments.PluginName}» не найден. " +
                    $"Загружено: [{string.Join(", ", PluginLoader.LoadPlugins().Select(p => p.Name))}]. " +
                    string.Join(" | ", PluginLoader.LastErrors));

            if (!descriptor.HasNetworks)
            {
                // Бот: сетей нет, экземпляр плагина без сети.
                return new GamePluginParticipant(descriptor.CreatePlugin(null));
            }

            var networks = descriptor.GetAvailableNetworks();
            string networkName;

            if (!string.IsNullOrWhiteSpace(arguments.NetworkName))
            {
                networkName = arguments.NetworkName;
                if (!networks.Any(n => string.Equals(n, networkName, StringComparison.OrdinalIgnoreCase)))
                    throw new FormatException(
                        $"Сеть «{networkName}» не найдена у плагина «{descriptor.Name}». " +
                        (networks.Count > 0
                            ? $"Доступно: [{string.Join(", ", networks)}]."
                            : "Сетей нет — создайте сеть в настройках игры."));
            }
            else
            {
                // Сеть по умолчанию, иначе первая доступная.
                networkName = networks.FirstOrDefault(
                                   n => string.Equals(n, "default", StringComparison.OrdinalIgnoreCase))
                               ?? networks.FirstOrDefault()
                               ?? throw new FormatException(
                                   $"У плагина «{descriptor.Name}» нет сетей. " +
                                   "Создайте сеть в настройках игры и укажите её ключом opponentnetwork:<Имя>.");
            }

            return new GamePluginParticipant(descriptor.CreatePlugin(networkName));
        }
    }
}
