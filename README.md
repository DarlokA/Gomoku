# Gomoku AI

Настольная игра «Гомоку» с графическим интерфейсом WPF и обучаемым ИИ на собственных нейронных сетях C#/.NET.

Проект включает игровое приложение, консольный тренер, инструменты визуализации обучения и браузер критических обучающих семплов.

## Возможности

- Игровое поле размером от 5×5 до 30×30 и настраиваемая длина выигрышной линии
- Игра человеком против ИИ или ИИ против ИИ
- Собственная реализация полносвязной нейронной сети и обратного распространения ошибки
- ε-greedy выбор ходов и ротационная оценка ходов
- Буфер критических обучающих семплов и несколько режимов обучения
- Продолжение обучения из сохранённого файла сети
- Консольный тренер с режимами `standard`, `bot`, `league` и `genetic`
- Матчи и подробные логи партий
- WPF-интерфейс для игры, настройки и запуска обучения
- Визуализатор реконструкции входов нейросети
- Инструмент анализа критических семплов

## Технологии

- C#
- .NET 8
- WPF
- MSTest
- Windows
- x64

Сторонние NuGet-пакеты не используются в основной графической библиотеке. Тестовый проект использует Microsoft.NET.Test.Sdk и MSTest.

## Структура решения

```text
GomokuGame/
├── AI/              нейронная сеть, ИИ, буферы семплов, обучение и игровые сессии
├── Models/          игровая доска, настройки, состояния и данные игроков
├── Services/        сериализация сетей, настройки и запуск тренера
├── ViewModels/      MVVM-модели главного окна, настройки и тренера
├── Views/           WPF-представления
└── GomokuGame.sln   Visual Studio solution

GomokuGame.Trainer/             консольный тренер и управление матчами
GomokuGame.Visualizer/          WPF-визуализатор реконструкции входов
GomokuGame.CriticalSamplesBrowser/ анализ и отображение критических семплов
GomokuGame.Tests/               MSTest-тесты основной логики
```

## Требования

- Windows 10/11
- .NET SDK 8.0
- Visual Studio 2022 с компонентами:
  - `.NET desktop development`
  - разработка приложений для рабочего стола Windows
- Архитектура `x64`

## Сборка и запуск

Клонируйте репозиторий и откройте решение:

```powershell
git clone https://github.com/DarlokA/Gomoku.git
cd Gomoku
start GomokuGame/GomokuGame.sln
```

Соберите и запустите проект `GomokuGame` из Visual Studio.

Альтернативно соберите весь solution из корня репозитория:

```powershell
dotnet build GomokuGame/GomokuGame.sln -c Release
```

Запуск основного приложения:

```powershell
dotnet run --project GomokuGame/GomokuGame.csproj -c Release
```

## Запуск тренера

Тренер поддерживает команды `train`, `match` и `matchlog`.

### Обучение одной сети методом self-play

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- train algorithm:standard width:9 height:9 win:5 games:10000 mode:C save:network
```

Короткий тестовый прогон:

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- train algorithm:standard width:9 height:9 win:5 games:100 chunk:10 mode:C save:test
```

### Другие режимы обучения

Обучение против бота:

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- train algorithm:bot width:9 height:9 win:5 games:20000 save:network_bot
```

Обучение с snapshots-соперниками:

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- train algorithm:league width:9 height:9 win:5 games:50000 warmup:1000 snapshotEvery:200 save:network_league
```

Генетическое обучение:

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- train algorithm:genetic width:9 height:9 win:5 chunk:50 population:4 eliteCount:2 mutationSigma:0.05 gamesPerPair:20 cycles:3 save:test_sigma
```

### Матч двух сетей

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- match width:9 height:9 win:5 games:500 x:network_a o:network_b
```

### Партия с подробным логом ходов

```powershell
dotnet run --project GomokuGame.Trainer/GomokuGame.Trainer.csproj -- matchlog width:9 height:9 win:5 x:network_a o:network_b epsilon:0 log:match1.txt
```

Полное описание аргументов находится в [`GomokuGame.Trainer/readme.txt`](GomokuGame.Trainer/readme.txt).

## Тесты

Запустите набор MSTest-тестов:

```powershell
dotnet test GomokuGame/GomokuGame.sln -c Release
```

Тесты покрывают игровую доску, нейронную сеть, обратный проход, выбор ходов, обучение, буфер критических семплов, сериализацию, тактическую логику и эквивалентность плагинов.

## Файлы сетей и настройки

Сети и настройки сохраняются в каталог документов пользователя:

```text
%USERPROFILE%\Documents\My Games\GomokuGame\
```

Основные файлы:

- `<имя>.json` — параметры сети, обучение, статистика и критический буфер
- `<имя>_ep<партии>.json` — контрольные точки
- `settings.json` — настройки приложения
- `pattern_logs/` — CSV-лог обучения
- `logs/` — логи игровых партий

## Дополнительные инструменты

### Визуализатор сети

`GomokuGame.Visualizer` загружает сохранённый JSON-файл сети и подбирает входные данные для заданного целевого выхода.

### Браузер критических семплов

Анализ буфера сохранённой сети:

```powershell
GomokuGame.CriticalSamplesBrowser.exe <путь.json> analyze 20
```

Анализ готового CSV-лога:

```powershell
GomokuGame.CriticalSamplesBrowser.exe <путь.csv> 20
```

## Лицензия

Проект распространяется по лицензии **MIT**. Это разрешает свободно использовать, копировать, изменять, объединять, публиковать, распространять, сублицензировать и продавать копии проекта при сохранении текста лицензии и уведомления об авторских правах.

Полный текст лицензии: [`LICENSE`](LICENSE).
