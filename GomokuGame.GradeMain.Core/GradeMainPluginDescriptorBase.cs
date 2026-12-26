using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.GradeMainCore
{
    /// <summary>
    /// Общая часть дескрипторов плагинов-режимов GradeMain.
    ///
    /// Плагин работает с сетями (<see cref="HasNetworks"/> = true): сети
    /// хранятся в <c>Документы\My Games\GomokuGame\[Имя плагина]\</c>
    /// (<see cref="PluginNetworkStore"/>). Поддерживает обучение
    /// (<see cref="SupportsTraining"/> = true) и отдаёт общие контролы
    /// настроек (игра — TTA; обучение — JSON training.json с полями,
    /// применимыми к режиму).
    /// </summary>
    public abstract class GradeMainPluginDescriptorBase : IGamePluginDescriptor
    {
        /// <summary>Имя сети по умолчанию (создаётся при первом запуске).</summary>
        public const string DefaultNetwork = "default";

        public abstract string Name { get; }

        /// <summary>Плагин работает с сетями — UI выбирает сеть.</summary>
        public bool HasNetworks => true;

        /// <summary>Плагин умеет учиться — доступен в окне обучения.</summary>
        public bool SupportsTraining => true;

        /// <summary>Показывать ли в контроле обучения поле Discount (режимы B–D).</summary>
        protected virtual bool ShowDiscount => false;

        /// <summary>Показывать ли поля весов атаки/защиты (режим D).</summary>
        protected virtual bool ShowAttackDefense => false;

        /// <summary>Создать экземпляр плагина-режима поверх готовой сети.</summary>
        protected abstract IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer);

        public IReadOnlyList<string> GetAvailableNetworks() =>
            PluginNetworkStore.GetNetworkNames(Name);

        public IGamePlugin CreatePlugin(string? networkName)
        {
            var name = string.IsNullOrWhiteSpace(networkName)
                ? DefaultNetwork
                : networkName;

            var path = PluginNetworkStore.NetworkPath(Name, name);
            bool isNew = !File.Exists(path);

            // LoadOrCreate валидирует топологию и проставляет путь сохранения.
            var player = PluginNetworkStore.LoadOrCreate(Name, name);

            // Новая сеть фиксируется в папке плагина — иначе список выбора
            // сетей оставался бы пустым.
            if (isNew)
                player.Save();

            var gameSettings = LoadGameSettings();

            var plugin = CreatePluginCore(
                player.Network,
                gameSettings.UseRotatingEvaluation,
                player.CriticalBuffer);

            // Плагин работает с той же сетью, что и player: помним связку,
            // чтобы SavePlugin сохранил обученные веса в файл плагина.
            _players.Add(plugin, player);

            return plugin;
        }

        public IGamePlugin? CreateTrainingPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            CreatePluginCore(network, useRotatingEvaluation, criticalBuffer);

        /// <summary>
        /// Создан ли плагин этим дескриптором (см. <see cref="IGamePluginDescriptor.Owns"/>).
        /// Виртуальный, чтобы наследники переопределяли реализацию интерфейса:
        /// новый метод в наследнике не попадает в карту интерфейса базового класса.
        /// </summary>
        public virtual bool Owns(IGamePlugin plugin) => false;

        public void SavePlugin(IGamePlugin plugin, string? networkName)
        {
            if (plugin == null) return;
            if (_players.TryGetValue(plugin, out var player))
                player.Save();
        }

        public IPluginSettingsControl? CreateGameSettingsControl() =>
            new Controls.GradeMainGameSettingsControl(Name);

        public IPluginSettingsControl? CreateTrainingSettingsControl() =>
            new Controls.GradeMainTrainingSettingsControl(Name, ShowDiscount, ShowAttackDefense);

        public string? TrainingSettingsPath =>
            PluginNetworkStore.TrainingSettingsPath(Name);

        private GradeMainGameSettings LoadGameSettings()
        {
            try
            {
                var path = PluginNetworkStore.SettingsPath(Name);
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<GradeMainGameSettings>(
                        File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — значения по умолчанию.
            }

            return new GradeMainGameSettings();
        }

        private readonly ConditionalWeakTable<IGamePlugin, AiPlayer> _players = new();
    }
}
