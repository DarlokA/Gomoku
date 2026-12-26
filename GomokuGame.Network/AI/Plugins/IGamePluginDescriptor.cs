using System.Collections.Generic;
using GomokuGame.AI;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Описание игрового плагина для UI и загрузчика: имя, поддержка сетей,
    /// список доступных плагину сетей и создание экземпляра плагина для игры.
    ///
    /// Плагин — отдельная сборка (DLL) в папке <c>Deploy\Plugins</c>, которую
    /// приложение загружает в рантайме (<c>Assembly.LoadFrom</c>). Загрузчик
    /// (<c>PluginLoader</c>) сканирует папку, находит все типы, реализующие
    /// этот интерфейс, и показывает их в UI.
    ///
    /// API плагина состоит из ДВУХ интерфейсов:
    /// - <see cref="IGamePlugin"/> — игра (выбор хода), обязателен для всех;
    /// - <see cref="ITrainingPlugin"/> — обучение; поддерживает ли плагин
    ///   обучение, сообщает признак <see cref="SupportsTraining"/>.
    ///
    /// Настройки плагина — его собственные: движок про них ничего не знает
    /// и получает готовый контрол (<see cref="IPluginSettingsControl"/>)
    /// отдельно для игры (<see cref="CreateGameSettingsControl"/>) и для
    /// обучения (<see cref="CreateTrainingSettingsControl"/>). Пользователь
    /// выбрал плагин в UI — показывается его панель настроек.
    ///
    /// Плагин может работать с сетями (<see cref="HasNetworks"/> = true):
    /// тогда UI выбирает конкретную сеть внутри плагина, а плагин хранит
    /// свои сети в <c>Документы\My Games\GomokuGame\[Имя плагина]\</c>.
    /// </summary>
    public interface IGamePluginDescriptor
    {
        /// <summary>
        /// Имя плагина. Одновременно совпадает с именем папки, где плагин
        /// хранит свои сети и настройки (<c>...\GomokuGame\[Имя]\</c>).
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Плагин работает с нейросетями — в UI можно выбрать конкретную сеть
        /// внутри плагина. У правилового бота — false.
        /// </summary>
        bool HasNetworks { get; }

        /// <summary>
        /// Плагин поддерживает обучение (реализует <see cref="ITrainingPlugin"/>).
        /// У правилового бота — false: в окне обучения такой плагин не выбирается.
        /// </summary>
        bool SupportsTraining { get; }

        /// <summary>
        /// Имена сетей, доступных этому плагину (без расширения). Пустой
        /// список, если плагин не работает с сетями (<see cref="HasNetworks"/> = false).
        /// </summary>
        IReadOnlyList<string> GetAvailableNetworks();

        /// <summary>
        /// Создать экземпляр плагина для игры.
        /// </summary>
        /// <param name="networkName">
        /// Имя сети внутри плагина. Учитывается только при
        /// <see cref="HasNetworks"/> = true; для плагина без сетей игнорируется.
        /// </param>
        IGamePlugin CreatePlugin(string? networkName);

        /// <summary>
        /// Создать обучающий плагин ПОВЕРХ готовой сети (CLI-тренер: сеть
        /// загружена по ключу <c>save:</c> и сохраняется в общем файле).
        /// Null — плагин не поддерживает такой способ создания (например,
        /// бот или плагин, не работающий с сетями).
        /// </summary>
        IGamePlugin? CreateTrainingPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) => null;

        /// <summary>
        /// Создан ли плагин этим дескриптором. Используется сериализацией состояния
        /// (клонирование/сохранение сети): по имени дескриптора плагин восстанавливается
        /// поверх новой сети и буфера.
        /// </summary>
        bool Owns(IGamePlugin plugin) => false;

        /// <summary>
        /// Сохранить состояние плагина (например, обученную сеть) в его
        /// хранилище. Вызывается после партии/обучения. Для плагинов без
        /// сохраняемого состояния — пустая реализация по умолчанию.
        /// </summary>
        /// <param name="plugin">Экземпляр, созданный этим дескриптором.</param>
        /// <param name="networkName">Сеть, с которой создан плагин (если есть).</param>
        void SavePlugin(IGamePlugin plugin, string? networkName) { }

        /// <summary>
        /// Контрол с настройками плагина ДЛЯ ИГРЫ (WPF-элемент). Null —
        /// у плагина нет игровых настроек. Новый экземпляр на каждый вызов:
        /// окно настроек показывает контрол выбранного плагина.
        /// </summary>
        IPluginSettingsControl? CreateGameSettingsControl() => null;

        /// <summary>
        /// Контрол с настройками плагина ДЛЯ ОБУЧЕНИЯ (WPF-элемент). Null —
        /// плагин не поддерживает обучение (<see cref="SupportsTraining"/> = false).
        /// </summary>
        IPluginSettingsControl? CreateTrainingSettingsControl() => null;

        /// <summary>
        /// Путь к JSON-файлу настроек обучения плагина (его читает
        /// CLI-тренер по ключу <c>settings:&lt;путь&gt;</c>). Null — плагин
        /// не поддерживает обучение.
        /// </summary>
        string? TrainingSettingsPath => null;

        /// <summary>
        /// Топология сети по умолчанию для этого плагина (CLI-тренер без ключа
        /// <c>topology:</c>). Null — стандартная GradeMain-топология.
        /// </summary>
        GomokuGame.AI.Configuration.NetworkTopology? DefaultTopology => null;

        /// <summary>
        /// Значение Discount по умолчанию для этого плагина (CLI-тренер без ключа
        /// <c>discount:</c>). Null — стандартное 0.9.
        /// </summary>
        double? DefaultDiscount => null;
    }
}