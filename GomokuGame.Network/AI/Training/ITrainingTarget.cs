namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Цель обучения для одного хода истории (режим A–E).
    /// Плагин-режим сам задаёт свою цель в <see cref="TrainingRunSettings.Target"/>.
    /// </summary>
    public interface ITrainingTarget
    {
        double Compute(
            MoveRecord move,
            int index,
            TrainingContext context);
    }
}