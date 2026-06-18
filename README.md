# HOI4 Save Editor

RU: WPF-редактор сохранений Hearts of Iron IV для ручной правки оперативников, учёных, научных комплексов, разведки альянса и пакетного переименования сейвов.

EN: a WPF Hearts of Iron IV save editor for operatives, scientists, research facilities, alliance intelligence, and batch save-file renaming.

## Возможности

- редактирование трейтов, навыка, имени, гражданства и портретов оперативников;
- редактирование трейтов, специализаций, имени и портретов учёных;
- изменение порядка научных комплексов и назначение вспомогательных учёных;
- редактирование слотов разведки альянса;
- пакетное переименование `.hoi4`-сейвов по стране игрока и дате внутри сейва;
- тестируемое ядро чтения/записи сейвов без привязки к WPF.

## Структура

- `HOI4SaveEditor.App` - WPF-приложение.
- `HOI4SaveEditor.Core` - модель сохранения, парсер, writer и сервисы.
- `HOI4SaveEditor.Tests` - MSTest-проверки парсинга, записи и утилит.

## Сборка

```powershell
dotnet build HOI4SaveEditor.slnx -c Debug
dotnet test HOI4SaveEditor.Tests\HOI4SaveEditor.Tests.csproj -c Debug
```

Release-сборка для локального ярлыка:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-release.ps1
```

Сейвы `.hoi4`, релизные бинарники и локальные дизайн-макеты намеренно исключены из git.
