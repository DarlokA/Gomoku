using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Trainer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Регрессия: разведённые особи генетики обязаны быть обучаемыми.
    /// Clone переносит MovePlugin родителя (поверх новой сети и буфера клона),
    /// поэтому «сырой» клон обучаем сам; AttachPlugin в CreateTrainableOffspring
    /// остаётся страховкой на случай, если плагин не перенёсся.
    /// </summary>
    [TestClass]
    public class GeneticBreedingTests
    {
        [TestMethod]
        public void Bred_Offspring_Has_Training_Plugin()
        {
            var parent = TrainingPlayerFactory.CreateWithPlugin(42);

            // Элита (чистый клон) и мутант — оба обязаны получить плагин.
            var eliteClone = GeneticTrainer.CreateTrainableOffspring(
                parent, sigma: 0.0, cloneSeed: 1001, "DiscountedWithShaping");
            var mutant = GeneticTrainer.CreateTrainableOffspring(
                parent, sigma: 0.05, cloneSeed: 1002, "DiscountedWithShaping");

            Assert.IsInstanceOfType(eliteClone.MovePlugin, typeof(IGamePlugin),
                "Элита-клон создана без обучающего плагина — TrainPhase следующего цикла упадёт");
            Assert.IsInstanceOfType(mutant.MovePlugin, typeof(IGamePlugin),
                "Мутант создан без обучающего плагина — TrainPhase следующего цикла упадёт");
        }

        [TestMethod]
        public void Bred_Offspring_Learns_Without_Throwing()
        {
            var parent = TrainingPlayerFactory.CreateWithPlugin(42);

            var mutant = GeneticTrainer.CreateTrainableOffspring(
                parent, sigma: 0.05, cloneSeed: 1001, "DiscountedWithShaping");

            // Та же последовательность, что в TrainPhase генетики:
            // обучение особи должно пройти без InvalidOperationException.
            var stats = GameSession.TrainMany(mutant, games: 1, boardWidth: 5, boardHeight: 5, winLength: 3);

            Assert.AreEqual(1, stats.GamesPlayed);
        }

        [TestMethod]
        public void Raw_Clone_Keeps_Plugin_And_Is_Trainable()
        {
            // Clone переносит плагин родителя: сеть и буфер клона независимы,
            // обучение «сырого» клона проходит без CreateTrainableOffspring.
            ClonePluginTests.EnsureRealPluginsLoaded();

            var parent = TrainingPlayerFactory.CreateWithPlugin(42);
            var rawClone = parent.Clone(1001);

            Assert.IsInstanceOfType(rawClone.MovePlugin, typeof(IGamePlugin),
                "Clone должен переносить обучающий плагин родителя");
            Assert.AreNotSame(rawClone.Network, parent.Network,
                "Сеть клона должна быть независимой");
            Assert.AreNotSame(rawClone.CriticalBuffer, parent.CriticalBuffer,
                "Буфер клона должен быть независимым");

            var stats = GameSession.TrainMany(rawClone, games: 1, boardWidth: 5, boardHeight: 5, winLength: 3);

            Assert.AreEqual(1, stats.GamesPlayed);
        }
    }
}
