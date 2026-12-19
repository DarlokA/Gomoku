using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GomokuGame.AI.Configuration;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Валидация JSON-настроек обучения плагина
    /// (<see cref="TrainingPluginSettings"/>).
    ///
    /// Рамки зеркалят движок (поле 5..30, линия 3..min) и парсеры CLI-тренера:
    /// всё, что здесь отклонено, сломало бы запуск обучения уже в тренере.
    /// Контрол настроек плагина вызывает этот валидатор перед запуском.
    /// </summary>
    public static class TrainingPluginSettingsValidator
    {
        /// <summary>
        /// Проверить настройки. Возвращает список ошибок; пустой — можно
        /// запускать обучение.
        /// </summary>
        public static IReadOnlyList<string> Validate(TrainingPluginSettings s)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));

            var errors = new List<string>();

            // Имя сети: пустое заменяется тренером на "network"; иначе — без
            // символов, запрещённых в именах файлов.
            if (!string.IsNullOrWhiteSpace(s.SaveName)
                && s.SaveName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                errors.Add($"Имя сети: «{s.SaveName}» содержит символы, недопустимые в имени файла.");
            else if (!string.IsNullOrWhiteSpace(s.SaveName)
                && GomokuGame.Services.PluginNetworkStore.IsReservedFileName(s.SaveName))
                errors.Add($"Имя сети: «{s.SaveName}» — служебное имя настроек плагина, выберите другое.");

            // Топология: пустая — значение по умолчанию тренера; заданную
            // проверяем сразу, чтобы FormatException не прервал обучение.
            if (!string.IsNullOrWhiteSpace(s.Topology))
            {
                try
                {
                    TopologyParser.Parse(s.Topology);
                }
                catch (FormatException ex)
                {
                    errors.Add("Топология: " + ex.Message);
                }
            }

            if (s.Chunk < 1)
                errors.Add($"Chunk: {s.Chunk} — минимальное значение 1.");

            // Алгоритм обучения — настройка тренера, а не плагина: контрол
            // плагина его не знает, поэтому JSON-поля валидируются целиком,
            // независимо от выбранного в тренере алгоритма.

            // Генетика.
            if (s.Population < 2)
                errors.Add($"Популяция: {s.Population} — минимальное значение 2.");
            if (s.EliteCount < 1 || s.EliteCount > s.Population)
                errors.Add($"Элита: {s.EliteCount} — допустимо от 1 до {s.Population}.");
            if (!double.IsFinite(s.MutationSigma) || s.MutationSigma < 0)
                errors.Add($"Мутация σ: {Format(s.MutationSigma)} — нужно не меньше 0.");
            if (s.GamesPerPair < 1)
                errors.Add($"Пар на пару: {s.GamesPerPair} — минимальное значение 1.");
            if (s.Cycles < 0)
                errors.Add($"Циклов: {s.Cycles} — минимальное значение 0.");

            // Градиентные алгоритмы: Games == 0 — бесконечное обучение (games:0),
            // отрицательное — ошибка.
            if (s.Games < 0)
                errors.Add($"Партий: {s.Games} — укажите больше 0 или 0 для бесконечного обучения.");
            if (!double.IsFinite(s.LearningRate) || s.LearningRate <= 0)
                errors.Add($"LR: {Format(s.LearningRate)} — нужно больше 0.");
            if (!double.IsFinite(s.Epsilon) || s.Epsilon < 0 || s.Epsilon > 1)
                errors.Add($"Epsilon: {Format(s.Epsilon)} — допустимо от 0 до 1.");

            if (s.DecayExplicit)
            {
                if (!double.IsFinite(s.Decay) || s.Decay <= 0 || s.Decay > 1)
                    errors.Add($"Decay: {Format(s.Decay)} — допустимо больше 0 и не больше 1.");
            }
            else
            {
                // Доля партий: от (0, 1] — при 0 тренер делит на ноль в авто-decay.
                if (!double.IsFinite(s.DecayTargetFraction)
                    || s.DecayTargetFraction <= 0 || s.DecayTargetFraction > 1)
                    errors.Add($"Доля партий (decayTarget): {Format(s.DecayTargetFraction)} — допустимо больше 0 и не больше 1.");
            }

            // Лига.
            if (s.Warmup < 0)
                errors.Add($"WarmUp: {s.Warmup} — минимальное значение 0.");
            if (s.SnapshotEvery < 1)
                errors.Add($"Snapshot: {s.SnapshotEvery} — минимальное значение 1.");

            return errors;
        }

        private static string Format(double value)
            => value.ToString(CultureInfo.InvariantCulture);
    }
}