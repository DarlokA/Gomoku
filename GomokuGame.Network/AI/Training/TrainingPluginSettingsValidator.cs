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
    ///
    /// Настройки, специфичные алгоритму обучения (Gradient/League/Genetic),
    /// проверяются только для выбранного алгоритма: population не имеет
    /// смысла для standard, а LR — для genetic.
    /// </summary>
    public static class TrainingPluginSettingsValidator
    {
        /// <summary>
        /// Проверить настройки. Возвращает список ошибок; пустой — можно
        /// запускать обучение.
        /// </summary>
        /// <param name="s">Настройки обучения плагина.</param>
        /// <param name="algorithm">
        /// Алгоритм обучения тренера (standard/opponent/league/genetic). Пустая
        /// строка или неизвестное значение — проверить все секции.
        /// </param>
        public static IReadOnlyList<string> Validate(
            TrainingPluginSettings s,
            string? algorithm = null)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));

            var errors = new List<string>();
            var common = s.Common;
            var gradient = s.Gradient;
            var league = s.League;
            var genetic = s.Genetic;

            string alg = (algorithm ?? "").Trim().ToLowerInvariant();
            bool known = alg is "standard" or "opponent" or "league" or "genetic";
            bool all = alg.Length == 0 || !known;
            bool checkGradient = all || alg is "standard" or "opponent" or "league";
            bool checkLeague = all || alg == "league";
            bool checkGenetic = all || alg == "genetic";

            // --- Общие настройки (все алгоритмы) ---

            // Имя сети: пустое заменяется тренером на "network"; иначе — без
            // символов, запрещённых в именах файлов.
            if (!string.IsNullOrWhiteSpace(common.SaveName))
            {
                if (!GomokuGame.Services.PluginNetworkStore.TryValidateName(
                        common.SaveName,
                        out var nameError))
                {
                    errors.Add($"Имя сети: «{common.SaveName}» — {nameError}");
                }
            }

            // Топология: пустая — значение по умолчанию тренера; заданную
            // проверяем сразу, чтобы FormatException не прервал обучение.
            if (!string.IsNullOrWhiteSpace(common.Topology))
            {
                try
                {
                    TopologyParser.Parse(common.Topology);
                }
                catch (FormatException ex)
                {
                    errors.Add("Топология: " + ex.Message);
                }
            }

            if (common.Chunk < 1)
                errors.Add($"Chunk: {common.Chunk} — минимальное значение 1.");

            // --- Градиентные алгоритмы (standard, opponent, league) ---

            if (checkGradient)
            {
                // Games == 0 — бесконечное обучение (games:0),
                // отрицательное — ошибка.
                if (gradient.Games < 0)
                    errors.Add($"Партий: {gradient.Games} — укажите больше 0 или 0 для бесконечного обучения.");
                if (!double.IsFinite(gradient.LearningRate) || gradient.LearningRate <= 0)
                    errors.Add($"LR: {Format(gradient.LearningRate)} — нужно больше 0.");
                if (!double.IsFinite(gradient.Epsilon) || gradient.Epsilon < 0 || gradient.Epsilon > 1)
                    errors.Add($"Epsilon: {Format(gradient.Epsilon)} — допустимо от 0 до 1.");

                // Параметры режимов B–D (Discount, веса атаки/защиты). Поля
                // общие для JSON всех плагинов; неиспользуемые значения
                // по умолчанию валидны.
                if (!double.IsFinite(gradient.Discount) || gradient.Discount <= 0 || gradient.Discount > 1)
                    errors.Add($"Discount: {Format(gradient.Discount)} — допустимо больше 0 и не больше 1.");
                if (!double.IsFinite(gradient.AttackWeight) || gradient.AttackWeight < 0 || gradient.AttackWeight > 1)
                    errors.Add($"Вес атаки (α): {Format(gradient.AttackWeight)} — допустимо от 0 до 1.");
                if (!double.IsFinite(gradient.DefenseWeight) || gradient.DefenseWeight < 0 || gradient.DefenseWeight > 1)
                    errors.Add($"Вес защиты (β): {Format(gradient.DefenseWeight)} — допустимо от 0 до 1.");
                if (!double.IsFinite(gradient.OpponentMoveValue) || gradient.OpponentMoveValue < 0 || gradient.OpponentMoveValue > 1)
                    errors.Add($"Цель на ходе соперника (opponentmovevalue): {Format(gradient.OpponentMoveValue)} — допустимо от 0 до 1.");

                if (gradient.DecayExplicit)
                {
                    if (!double.IsFinite(gradient.Decay) || gradient.Decay <= 0 || gradient.Decay > 1)
                        errors.Add($"Decay: {Format(gradient.Decay)} — допустимо больше 0 и не больше 1.");
                }
                else
                {
                    // Доля партий: от (0, 1] — при 0 тренер делит на ноль в авто-decay.
                    if (!double.IsFinite(gradient.DecayTargetFraction)
                        || gradient.DecayTargetFraction <= 0 || gradient.DecayTargetFraction > 1)
                        errors.Add($"Доля партий (decayTarget): {Format(gradient.DecayTargetFraction)} — допустимо больше 0 и не больше 1.");
                }
            }

            // --- Лига (league) ---

            if (checkLeague)
            {
                if (league.Warmup < 0)
                    errors.Add($"WarmUp: {league.Warmup} — минимальное значение 0.");
                if (league.SnapshotEvery < 1)
                    errors.Add($"Snapshot: {league.SnapshotEvery} — минимальное значение 1.");
            }

            // --- Генетика (genetic) ---

            if (checkGenetic)
            {
                if (genetic.Population < 2)
                    errors.Add($"Популяция: {genetic.Population} — минимальное значение 2.");
                if (genetic.EliteCount < 1 || genetic.EliteCount > genetic.Population)
                    errors.Add($"Элита: {genetic.EliteCount} — допустимо от 1 до {genetic.Population}.");
                if (!double.IsFinite(genetic.MutationSigma) || genetic.MutationSigma < 0)
                    errors.Add($"Мутация σ: {Format(genetic.MutationSigma)} — нужно не меньше 0.");
                if (genetic.GamesPerPair < 1)
                    errors.Add($"Пар на пару: {genetic.GamesPerPair} — минимальное значение 1.");
                if (genetic.Cycles < 0)
                    errors.Add($"Циклов: {genetic.Cycles} — минимальное значение 0.");
            }

            return errors;
        }

        private static string Format(double value)
            => value.ToString(CultureInfo.InvariantCulture);
    }
}
