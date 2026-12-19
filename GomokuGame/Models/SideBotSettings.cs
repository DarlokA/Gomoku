using System;
using System.Collections.Generic;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Models
{
    /// <summary>
    /// Настройки компьютера за одну из сторон (X или O).
    /// Хранят в settings.json только ИМЕНА (плагин + сеть), а не объекты:
    /// фактическое создание плагина происходит при старте партии.
    /// </summary>
    public class SideBotSettings
    {
        private string _pluginName = "";
        private string _networkName = "";

        /// <summary>
        /// Имя выбранного плагина (из Deploy\Plugins). Пустая строка —
        /// плагин не выбран.
        /// </summary>
        public string PluginName
        {
            get => _pluginName;
            set
            {
                if (_pluginName == value) return;
                _pluginName = value;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Имя выбранной сети внутри плагина с сетями. Для плагинов без
        /// сетей игнорируется.
        /// </summary>
        public string NetworkName
        {
            get => _networkName;
            set
            {
                if (_networkName == value) return;
                _networkName = value;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Уведомление об изменении имени (для пересчёта списка сетей в UI).</summary>
        public event EventHandler? Changed;
    }

    /// <summary>
    /// Элемент списка плагинов для ComboBox в UI: имя + признак
    /// «работает с сетями» + ссылка на дескриптор для создания плагина.
    /// </summary>
    public sealed class PluginChoiceItem
    {
        public required IGamePluginDescriptor Descriptor { get; init; }

        public string Name => Descriptor.Name;

        public bool HasNetworks => Descriptor.HasNetworks;

        public bool SupportsTraining => Descriptor.SupportsTraining;

        public override string ToString() => Name;
    }
}