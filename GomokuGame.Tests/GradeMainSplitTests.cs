using System;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;
using GomokuGame.Models;
using GomokuGame.Plugins.AttackDefenseShaping;
using GomokuGame.Plugins.DiscountedOutcome;
using GomokuGame.Plugins.DiscountedWithShaping;
using GomokuGame.Plugins.LineLengthOnly;
using GomokuGame.Plugins.LocalTactical;
using GomokuGame.Plugins.OutcomeCorrection;
using GomokuGame.Trainer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Распил GradeMain на общую библиотеку Core и пять плагинов-режимов:
    /// каждый плагин задаёт свою цель обучения, режим обучения задаётся
    /// плагином (ключ plugin:), а не JSON/mode:; дескрипторы умеют создать
    /// плагин поверх готовой сети для CLI-тренера.
    /// </summary>
    [TestClass]
    public class GradeMainSplitTests
    {
        private static readonly string[] PluginNames =
        {
            "LineLengthOnly",
            "DiscountedOutcome",
            "DiscountedWithShaping",
            "AttackDefenseShaping",
            "LocalTactical",
            "OutcomeCorrection"
        };

        private static GradeMainPluginBase CreatePlugin(string name, NeuralNetwork network)
        {
            return name switch
            {
                "LineLengthOnly" => new LineLengthOnlyPlugin(network),
                "DiscountedOutcome" => new DiscountedOutcomePlugin(network),
                "DiscountedWithShaping" => new DiscountedWithShapingPlugin(network),
                "AttackDefenseShaping" => new AttackDefenseShapingPlugin(network),
                "LocalTactical" => new LocalTacticalPlugin(network),
                "OutcomeCorrection" => new OutcomeCorrectionPlugin(network),
                _ => throw new ArgumentOutOfRangeException(nameof(name))
            };
        }

        private static IGamePluginDescriptor CreateDescriptor(string name)
        {
            return name switch
            {
                "LineLengthOnly" => new LineLengthOnlyDescriptor(),
                "DiscountedOutcome" => new DiscountedOutcomeDescriptor(),
                "DiscountedWithShaping" => new DiscountedWithShapingDescriptor(),
                "AttackDefenseShaping" => new AttackDefenseShapingDescriptor(),
                "LocalTactical" => new LocalTacticalDescriptor(),
                "OutcomeCorrection" => new OutcomeCorrectionDescriptor(),
                _ => throw new ArgumentOutOfRangeException(nameof(name))
            };
        }

        [DataTestMethod]
        [DataRow("LineLengthOnly", typeof(LineLengthTarget), AiPlayer.LearningMode.LineLengthOnly)]
        [DataRow("DiscountedOutcome", typeof(DiscountedOutcomeTarget), AiPlayer.LearningMode.DiscountedOutcome)]
        [DataRow("DiscountedWithShaping", typeof(DiscountedWithShapingTarget), AiPlayer.LearningMode.DiscountedWithShaping)]
        [DataRow("AttackDefenseShaping", typeof(AttackDefenseTarget), AiPlayer.LearningMode.AttackDefenseShaping)]
        [DataRow("LocalTactical", typeof(LocalTacticalTarget), AiPlayer.LearningMode.LocalTactical)]
        [DataRow("OutcomeCorrection", typeof(OutcomeCorrectionTarget), AiPlayer.LearningMode.OutcomeCorrection)]
        public void Plugin_Sets_Its_Own_Target_And_Mode(
            string pluginName,
            Type expectedTargetType,
            AiPlayer.LearningMode expectedMode)
        {
            var plugin = CreatePlugin(pluginName, AiPlayer.CreateFresh(42).Network);

            Assert.IsNotNull(plugin.TrainingSettings.Target);
            Assert.AreEqual(expectedTargetType, plugin.TrainingSettings.Target!.GetType(),
                $"{pluginName}: цель обучения");
            Assert.AreEqual(expectedMode, plugin.TrainingSettings.Mode,
                $"{pluginName}: режим обучения");
            Assert.IsTrue(plugin.Name.Contains(pluginName),
                $"{pluginName}: имя плагина содержит режим ({plugin.Name})");
        }

        [TestMethod]
        public void SyncFrom_Player_Does_Not_Replace_Plugin_Target()
        {
            // Режим плагина фиксирован: подключение к игроку (SyncFrom)
            // переносит гиперпараметры, но цель обучения остаётся плагиновой.
            var ai = AiPlayer.CreateFresh(42);
            ai.Mode = AiPlayer.LearningMode.DiscountedWithShaping;

            var plugin = new LineLengthOnlyPlugin(ai.Network);
            ai.MovePlugin = plugin;

            Assert.IsInstanceOfType(plugin.TrainingSettings.Target, typeof(LineLengthTarget),
                "Цель плагина не должна подменяться режимом игрока");
        }

        [TestMethod]
        public void All_Plugins_Learn_From_Transcript()
        {
            foreach (string name in PluginNames)
            {
                var network = AiPlayer.CreateFresh(42).Network;
                var plugin = CreatePlugin(name, network);

                var board = new GameBoard(9, 5);
                board[4, 4] = CellState.Own;
                board[4, 5] = CellState.Own;
                board[4, 6] = CellState.Own;
                board[3, 4] = CellState.Enemy;
                board[3, 5] = CellState.Enemy;

                var transcript = new GameTranscript(9, 9, 5);
                transcript.AddMove(new TranscriptMove
                {
                    Field = Playfield.From(board, CellState.Own),
                    Player = CellState.Own,
                    X = 3,
                    Y = 2,
                    Sample = new TranscriptSample
                    {
                        X = 3,
                        Y = 2,
                        Criticality = 0.5,
                        Weight = 1.0,
                        IsForcedCorrection = false,
                        IsCritical = false
                    }
                });
                transcript.Complete(CellState.Own);

                double loss = plugin.LearnFromGame(transcript);

                Assert.IsTrue(loss > 0, $"{name}: обучение по транскрипту даёт ненулевой loss");
                Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained,
                    $"{name}: эпизод обучения засчитан");
            }
        }

        [TestMethod]
        public void Descriptors_Create_Training_Plugin_Surface_Network()
        {
            foreach (string name in PluginNames)
            {
                var descriptor = CreateDescriptor(name);
                Assert.AreEqual(name, descriptor.Name);
                Assert.IsTrue(descriptor.HasNetworks, $"{name}: работает с сетями");
                Assert.IsTrue(descriptor.SupportsTraining, $"{name}: поддерживает обучение");
                Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.TrainingSettingsPath),
                    $"{name}: путь training.json задан");

                var network = AiPlayer.CreateFresh(42).Network;
                var plugin = descriptor.CreateTrainingPlugin(
                    network, useRotatingEvaluation: false, new CriticalSampleBuffer());

                Assert.IsNotNull(plugin, $"{name}: CreateTrainingPlugin поверх сети");
                Assert.IsInstanceOfType(plugin, typeof(IGamePlugin));
                Assert.IsInstanceOfType(plugin, typeof(ITrainingPlugin));
                Assert.IsNotNull(((ITrainingPlugin)plugin!).TrainingSettings.Target,
                    $"{name}: плагин создан со своей целью обучения");
            }
        }

        [TestMethod]
        public void Parser_Default_Plugin_Is_DiscountedWithShaping()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

            Assert.AreEqual("DiscountedWithShaping", parsed.Plugin);
        }

        [TestMethod]
        public void Parser_Explicit_Plugin_Is_Used()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["plugin"] = "LocalTactical"
                });

            Assert.AreEqual("LocalTactical", parsed.Plugin);
        }
    }
}
