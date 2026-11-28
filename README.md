# ООАИП — Space Battle

Две команды по пять кораблей играют 120 игровых секунд. Демонстрация отправляет приказы через очередь, читает реальные события сервера и записывает результат в `match-result.json`. Чтобы указать другой файл, передайте путь после `--`.

```sh
dotnet run --project Demo
dotnet test OOAIP3.sln --collect:"XPlat Code Coverage" --results-directory TestResults
python3 tools/check_coverage.py TestResults
```

Используйте .NET 8 и свежую папку результатов для каждого измерения. Проверка требует минимум 90% строк и ветвей по каждой измеряемой сборке. Четыре адаптера корабля, команды и их IoC-фабрики создаются во время сборки по описаниям из `SpaceBattle/Server/GameCommands.targets`. Компилируемые исходники генерации находятся в `SpaceBattle/obj/Debug/net8.0/ShipBindings.g.cs` для сборки Debug.
