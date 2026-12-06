Packing2D
=========

Библиотека решает задачу двумерной упаковки методом генетического программирования:
требуется максимально компактно расположить на плоскости заданный набор
прямоугольников со сторонами 1, 2 и 3. Фигуры не пересекаются, стороны параллельны
осям, повороты запрещены. Метрика компактности - площадь ограничивающего
прямоугольника.

```csharp
var figures = Enumerable.Repeat(new Figure(2, 2), 20)
    .Concat(Enumerable.Repeat(new Figure(3, 3), 10))
    .ToArray();

var solver = new PackingSolver(figures, new GeneticOptions { MaxGenerations = 500 });
var progress = new Progress<GenerationReport>(r =>
    Console.WriteLine($"{r.Generation}: {r.BestArea} ({r.BestDensity:P1})"));

Packing packing = await solver.RunAsync(progress, token);
```

Поиск останавливается по `CancellationToken`, по достижению `MaxGenerations`
или досрочно, если найдена упаковка без единой пустой клетки. В любом случае
возвращается лучшее найденное решение: координаты левых нижних вершин фигур
в векторах `Packing.X` и `Packing.Y`.

Приспособленность всей популяции вычисляется параллельно; число рабочих потоков
задаётся свойством `GeneticOptions.MaxDegreeOfParallelism`.
