using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Services
{
    /// <summary>
    /// Загрузчик игровых плагинов из папки установки <c>Deploy\Plugins</c>.
    ///
    /// Плагин — отдельная сборка (DLL), реализующая <see cref="IGamePluginDescriptor"/>.
    /// Загрузчик сканирует папку плагинов, грузит каждую DLL через
    /// <see cref="Assembly.LoadFrom(string)"/> и находит все конкретные типы,
    /// реализующие дескриптор. Результат кэшируется (одновременно плагинов
    /// может быть загружено два — за X и за O — это два экземпляра, выбранных
    /// из одного и того же списка).
    ///
    /// Зависимости плагинов (например, <c>GomokuGame.Network.dll</c> и
    /// <c>GomokuGame.GradeMainCore.dll</c>) разрешаются через
    /// <c>AssemblyResolve</c>: сначала уже загруженные сборки, затем файл
    /// рядом с приложением (<c>AppContext.BaseDirectory</c>), в родительской
    /// папке плагинов (Deploy) и в самой папке плагинов.
    ///
    /// Живёт в <c>GomokuGame.Network</c>, чтобы загрузчик был доступен и
    /// WPF-приложению, и консольному CLI-тренеру без ссылки на приложение.
    /// </summary>
    public static class PluginLoader
    {
        private static string _pluginsDirectory =
            Path.Combine(AppContext.BaseDirectory, "Plugins");
        private static bool _pluginsDirectoryExplicit;

        /// <summary>
        /// Папка плагинов. По умолчанию — <c>Plugins</c> рядом с исполняемым
        /// файлом (в конфигурации Deploy это <c>Deploy\Plugins</c>).
        /// Задаётся до первого <see cref="LoadPlugins"/> (например, в тестах).
        /// </summary>
        public static string PluginsDirectory
        {
            get => _pluginsDirectory;
            set
            {
                _pluginsDirectory = value;
                _pluginsDirectoryExplicit = true;
            }
        }

        private static List<IGamePluginDescriptor>? _cache;
        private static bool _resolveHooked;

        /// <summary>
        /// Диагностика последней загрузки: почему какие-то DLL не дали
        /// дескрипторов (исключение при загрузке/создании). Пустой список,
        /// если всё загрузилось без ошибок. Полезно для UI/отладки.
        /// </summary>
        public static IReadOnlyList<string> LastErrors { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Список загруженных описаний плагинов (отсортирован по имени).
        /// Пустой список, если папка плагинов отсутствует или DLL не читаются —
        /// загрузчик не роняет приложение.
        /// </summary>
        public static IReadOnlyList<IGamePluginDescriptor> LoadPlugins()
        {
            if (_cache != null)
                return _cache;

            EnsureResolveHook();

            var result = new List<IGamePluginDescriptor>();
            var errors = new List<string>();
            var dir = ResolvePluginsDirectory();

            if (Directory.Exists(dir))
            {
                foreach (var dll in Directory.GetFiles(dir, "*.dll"))
                {
                    try
                    {
                        var asm = Assembly.LoadFrom(dll);

                        foreach (var type in SafeGetTypes(asm, dll, errors))
                        {
                            if (!typeof(IGamePluginDescriptor).IsAssignableFrom(type))
                                continue;
                            if (type.IsInterface || type.IsAbstract)
                                continue;

                            if (Activator.CreateInstance(type) is IGamePluginDescriptor descriptor)
                            {
                                try
                                {
                                    GomokuGame.Services.PluginNetworkStore.ValidatePluginName(descriptor.Name);
                                    result.Add(descriptor);
                                }
                                catch (ArgumentException ex)
                                {
                                    errors.Add($"{Path.GetFileName(dll)}: {ex.Message}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        // Нечитаемая DLL / исключение в конструкторе — пропускаем.
                        errors.Add($"{Path.GetFileName(dll)}: {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            else
            {
                errors.Add($"Папка плагинов не найдена: {dir}");
            }

            // Дубликаты неоднозначны для выбора и сохранения сетей. Оставляем
            // только уникальное имя, а остальные фиксируем в диагностике.
            var unique = new List<IGamePluginDescriptor>();
            var duplicateGroups = result
                .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1);

            foreach (var group in duplicateGroups)
            {
                errors.Add(
                    $"Дубликат имени плагина «{group.Key}»: загрузится только один экземпляр.");
            }

            foreach (var descriptor in result
                         .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                         .Select(g => g.First()))
            {
                unique.Add(descriptor);
            }

            // Стабильная сортировка по имени плагина.
            var sorted = unique
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _cache = sorted;
            LastErrors = errors;
            return sorted;
        }

        /// <summary>Сбросить кэш (перезагрузить плагины с диска).</summary>
        public static void Refresh() => _cache = null;

        /// <summary>
        /// Найти дескриптор плагина по имени (для выбора в UI / тестах).
        /// Null, если плагин с таким именем не загружен.
        /// </summary>
        public static IGamePluginDescriptor? FindPlugin(string name) =>
            LoadPlugins().FirstOrDefault(d =>
                string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Фактическая папка плагинов. Если папка по умолчанию не задана явно
        /// и не существует (CLI-тренер запущен из своего bin), ищем
        /// <c>Deploy\Plugins</c> вверх от каталога приложения.
        /// </summary>
        private static string ResolvePluginsDirectory()
        {
            if (Directory.Exists(_pluginsDirectory) || _pluginsDirectoryExplicit)
                return _pluginsDirectory;

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "Deploy", "Plugins");
                if (Directory.Exists(candidate))
                {
                    // Запоминаем фактическую папку: от её родителя (Deploy)
                    // AssemblyResolve ищет общие библиотеки (GradeMain.Core).
                    _pluginsDirectory = candidate;
                    return candidate;
                }
            }

            return _pluginsDirectory;
        }

        /// <summary>
        /// Разрешение зависимостей плагинов: если сборка не найдена автоматически,
        /// ищем её рядом с приложением и в папке плагинов. Так плагин, ссылающийся
        /// на GomokuGame.Network и GomokuGame.GradeMainCore, получает уже
        /// загруженную или выложенную копию.
        /// </summary>
        private static void EnsureResolveHook()
        {
            if (_resolveHooked) return;
            _resolveHooked = true;

            System.AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
        }

        private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
        {
            var simpleName = new AssemblyName(args.Name).Name;
            if (string.IsNullOrEmpty(simpleName)) return null;

            // 1. Уже загруженная сборка (контракт GomokuGame.Network и т.п.).
            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a =>
                    string.Equals(a.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase));
            if (loaded != null) return loaded;

            // 2. Файл рядом с приложением / в родителе папки плагинов / в самой папке плагинов.
            var directories = new List<string> { AppContext.BaseDirectory };
            if (!string.IsNullOrEmpty(_pluginsDirectory))
            {
                var parent = Path.GetDirectoryName(_pluginsDirectory);
                if (!string.IsNullOrEmpty(parent))
                    directories.Add(parent);
                directories.Add(_pluginsDirectory);
            }

            foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var candidate = Path.Combine(directory, simpleName + ".dll");
                if (!File.Exists(candidate)) continue;

                try { return Assembly.LoadFrom(candidate); }
                catch { /* не удаётся — пробуем следующую папку */ }
            }

            return null;
        }

        private static IEnumerable<Type> SafeGetTypes(
            Assembly asm, string dll, List<string> errors)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                // Частично загружаемый тип — берём те, что удалось.
                var loaderMessages = ex.LoaderExceptions
                    .Where(e => e != null)
                    .Select(e => e!.GetType().Name + ": " + e.Message)
                    .Distinct()
                    .ToList();
                errors.Add($"{Path.GetFileName(dll)} (частичная загрузка типов): " +
                           string.Join(" | ", loaderMessages));
                return ex.Types.Where(t => t != null)!;
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(dll)}: {ex.GetType().Name}: {ex.Message}");
                return Array.Empty<Type>();
            }
        }
    }
}
