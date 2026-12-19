using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.DiscountedWithShaping;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Гиперпараметры обучения принадлежат плагину: <c>TrainingRunSettings</c>
    /// активного плагина — фактический владелец значений, а свойства AiPlayer
    /// — фасад, проксирующий на него. Цикл обучения (GameLearningRunner)
    /// читает значения из плагина, поэтому настройка через ai.* обязана
    /// доходить именно туда.
    /// </summary>
    [TestClass]
    public class PluginOwnsHyperparametersTests
    {
        private static AiPlayer CreateWithPlugin(out DiscountedWithShapingPlugin plugin)
        {
            var ai = AiPlayer.CreateFresh(42);
            plugin = new DiscountedWithShapingPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;
            return ai;
        }

        [TestMethod]
        public void Setting_On_Player_Writes_Through_To_Plugin()
        {
            var ai = CreateWithPlugin(out var plugin);

            ai.LearningRate = 0.5;
            ai.Discount = 0.75;
            ai.Mode = AiPlayer.LearningMode.AttackDefenseShaping;
            ai.Correction = AiPlayer.CorrectionMode.Off;
            ai.AttackWeight = 0.2;
            ai.DefenseWeight = 0.9;

            Assert.AreEqual(0.5, plugin.TrainingSettings.LearningRate, 0.0,
                "LearningRate должен лечь в настройки плагина");
            Assert.AreEqual(0.75, plugin.TrainingSettings.Discount, 0.0,
                "Discount должен лечь в настройки плагина");
            Assert.AreEqual(AiPlayer.LearningMode.AttackDefenseShaping,
                plugin.TrainingSettings.Mode, "Mode должен лечь в настройки плагина");
            Assert.AreEqual(AiPlayer.CorrectionMode.Off,
                plugin.TrainingSettings.Correction, "Correction должен лечь в настройки плагина");
            Assert.AreEqual(0.2, plugin.TrainingSettings.AttackWeight, 0.0);
            Assert.AreEqual(0.9, plugin.TrainingSettings.DefenseWeight, 0.0);
        }

        [TestMethod]
        public void Player_Reads_Back_Values_Set_On_Plugin_Directly()
        {
            // Плагин — владелец: значение, выставленное напрямую в его
            // настройках, должно читаться и через фасад игрока (его читает движок).
            var ai = CreateWithPlugin(out var plugin);

            plugin.TrainingSettings.Correction = AiPlayer.CorrectionMode.All;
            plugin.TrainingSettings.Mode = AiPlayer.LearningMode.LocalTactical;
            plugin.TrainingSettings.LearningRate = 0.02;

            Assert.AreEqual(AiPlayer.CorrectionMode.All, ai.Correction,
                "Движок (через ai.Correction) видит значение плагина");
            Assert.AreEqual(AiPlayer.LearningMode.LocalTactical, ai.Mode);
            Assert.AreEqual(0.02, ai.LearningRate, 0.0);
        }

        [TestMethod]
        public void Plugin_Inherits_Hyperparams_Set_Before_Attach()
        {
            // Значения, выставленные на игроке ДО подключения обучающего
            // плагина, наследуются им при подключении (сеттер MovePlugin).
            var ai = AiPlayer.CreateFresh(42);
            ai.Correction = AiPlayer.CorrectionMode.Off;
            ai.Mode = AiPlayer.LearningMode.LineLengthOnly;
            ai.LearningRate = 0.03;

            var plugin = new DiscountedWithShapingPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;

            Assert.AreEqual(AiPlayer.CorrectionMode.Off, plugin.TrainingSettings.Correction);
            Assert.AreEqual(AiPlayer.LearningMode.LineLengthOnly, plugin.TrainingSettings.Mode);
            Assert.AreEqual(0.03, plugin.TrainingSettings.LearningRate, 0.0);
        }

        [TestMethod]
        public void Counters_Are_Single_Source_Through_Plugin()
        {
            // EpisodesTrained ведёт цикл обучения в настройках плагина;
            // фасад обязан показывать то же число (без двойного счёта).
            var ai = CreateWithPlugin(out var plugin);

            Assert.AreEqual(0, ai.EpisodesTrained);
            Assert.AreEqual(0, plugin.TrainingSettings.EpisodesTrained);

            plugin.TrainingSettings.EpisodesTrained = 5;
            Assert.AreEqual(5, ai.EpisodesTrained,
                "Фасад читает счётчик из плагина — одна копия, не две");
        }

        [TestMethod]
        public void Without_Plugin_Player_Keeps_Own_Hyperparams()
        {
            // Прямой путь без плагина: свойства остаются авто-значениями игрока.
            var ai = AiPlayer.CreateFresh(42);

            ai.Mode = AiPlayer.LearningMode.DiscountedOutcome;
            ai.Correction = AiPlayer.CorrectionMode.Once;
            ai.LearningRate = 0.07;

            Assert.AreEqual(AiPlayer.LearningMode.DiscountedOutcome, ai.Mode);
            Assert.AreEqual(AiPlayer.CorrectionMode.Once, ai.Correction);
            Assert.AreEqual(0.07, ai.LearningRate, 0.0);
        }

        [TestMethod]
        public void Epsilon_Stays_On_Player_With_Plugin()
        {
            // ε-greedy — решение движка, а не обучения: не переезжает в плагин.
            var ai = CreateWithPlugin(out _);

            ai.Epsilon = 0.42;
            Assert.AreEqual(0.42, ai.Epsilon, 0.0);
        }
    }
}
