using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Trainer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Регрессия: разведённые особи генетики обязаны быть обучаемыми.
    /// Clone/MutateFrom не переносят MovePlugin (плагин привязан к сети и
    /// буферу конкретного игрока), поэтому новая особь получает плагин
    /// только через GeneticTrainer.CreateTrainableOffspring. Без этого
    /// TrainPhase следующего цикла падал с RequireTrainingPlugin.
    /// </summary>
    [TestClass]
    public class GeneticBreedingTests
    {
        [TestMethod]
        public void Bred_Offspring_Has_Training_Plugin()
        {
            var parent = TrainingPlayerFactory.CreateWithPlugin(42);
            parent.Mode = AiPlayer.LearningMode.DiscountedWithShaping;

            // Элита (чистый клон) и мутант — оба обязаны получить плагин.
            var eliteClone = GeneticTrainer.CreateTrainableOffspring(
                parent, sigma: 0.0, cloneSeed: 1001, parent.Mode);
            var mutant = GeneticTrainer.CreateTrainableOffspring(
                parent, sigma: 0.05, cloneSeed: 1002, parent.Mode);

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
                parent, sigma: 0.05, cloneSeed: 1001, AiPlayer.LearningMode.DiscountedWithShaping);

            // Та же последовательность, что в TrainPhase генетики:
            // обучение особи должно пройти без InvalidOperationException.
            var stats = GameSession.TrainMany(mutant, games: 1, boardWidth: 5, boardHeight: 5, winLength: 3);

            Assert.AreEqual(1, stats.GamesPlayed);
        }

        [TestMethod]
        public void Raw_Clone_Without_Plugin_Is_Not_Trainable()
        {
            // Документирует причину бага: «сырой» Clone не переносит плагин,
            // и обучение напрямую через него запрещено. CreateTrainableOffspring
            // закрывает этот разрыв — см. тесты выше.
            var parent = TrainingPlayerFactory.CreateWithPlugin(42);
            var rawClone = parent.Clone(1001);

            Assert.IsNull(rawClone.MovePlugin,
                "Clone внезапно начал переносить плагин — пересмотрите контракт CreateTrainableOffspring");
            Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.TrainMany(rawClone, games: 1, boardWidth: 5, boardHeight: 5, winLength: 3));
        }
    }
}
