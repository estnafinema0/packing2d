using System;
using System.Collections.Generic;
using System.Numerics;

namespace Packing2D
{
    /// <summary>
    /// Декодер экземпляра решения: превращает порядок укладки фигур и ширину
    /// полосы в координаты левых нижних вершин.
    ///
    /// Фигуры укладываются по правилу "левее и ниже": очередная фигура попадает
    /// в самую нижнюю из допустимых строк, а в ней - в самую левую позицию.
    /// В отличие от контурной эвристики, такая укладка заполняет и дырки под
    /// нависающими фигурами, что для фигур со сторонами 1, 2 и 3 даёт заметный
    /// выигрыш в плотности.
    ///
    /// Занятые клетки хранятся в битовой маске: одна строка плоскости - это
    /// несколько 64-разрядных слов. Проверка "куда влезает фигура шириной w"
    /// делается сразу для всей строки: если f - маска свободных клеток, то
    /// f и (f >> 1) и ... и (f >> w-1) - это маска левых границ всех подходящих
    /// позиций, а номер младшего единичного бита - искомая координата x.
    ///
    /// Класс не потокобезопасен: каждый поток работает со своим экземпляром.
    /// </summary>
    internal sealed class BottomLeftDecoder
    {
        private const int BitsPerWord = 64;

        private readonly Figure[] figures;
        private readonly int maxFigureWidth;
        private readonly int maxFigureHeight;
        private readonly int words;

        /// <summary>Занятые клетки плоскости: words слов на каждую строку</summary>
        private ulong[] grid;
        private int allocatedRows;
        private int touchedRows;

        /// <summary>Маска свободных позиций в просматриваемой строке</summary>
        private readonly ulong[] free;

        /// <summary>Вспомогательная маска для подсчёта контура упаковки</summary>
        private readonly ulong[] seen;

        /// <summary>
        /// Нижняя граница поиска для каждого типоразмера w x h. Клетки только
        /// занимаются, поэтому строка, в которую фигура уже не влезла, не станет
        /// подходящей и дальше - поиск каждый раз продолжается с этой границы.
        /// </summary>
        private readonly int[] lowestRow;

        private readonly int[] xs;
        private readonly int[] ys;

        private int stripWidth;

        public BottomLeftDecoder(Figure[] figures, int maxStripWidth)
        {
            this.figures = figures;

            foreach (var figure in figures)
            {
                if (figure.Width > maxFigureWidth) maxFigureWidth = figure.Width;
                if (figure.Height > maxFigureHeight) maxFigureHeight = figure.Height;
            }

            words = (Math.Max(maxStripWidth, maxFigureWidth) + BitsPerWord - 1) / BitsPerWord;
            free = new ulong[words];
            seen = new ulong[words];
            lowestRow = new int[(maxFigureWidth + 1) * (maxFigureHeight + 1)];
            xs = new int[figures.Length];
            ys = new int[figures.Length];

            allocatedRows = 16;
            grid = new ulong[allocatedRows * words];
        }

        /// <summary>Ширина ограничивающего прямоугольника последней упаковки</summary>
        public int UsedWidth { get; private set; }

        /// <summary>Высота ограничивающего прямоугольника последней упаковки</summary>
        public int UsedHeight { get; private set; }

        /// <summary>
        /// Укладывает фигуры в указанном порядке в полосу заданной ширины
        /// и возвращает приспособленность полученного решения.
        /// </summary>
        public Fitness Decode(int[] order, int width)
        {
            if (width < maxFigureWidth)
                throw new ArgumentOutOfRangeException(nameof(width), "Strip is narrower than the widest figure");

            Reset(width);

            foreach (int index in order)
            {
                var figure = figures[index];
                Place(figure.Width, figure.Height, out int x, out int y);

                xs[index] = x;
                ys[index] = y;

                if (x + figure.Width > UsedWidth) UsedWidth = x + figure.Width;
                if (y + figure.Height > UsedHeight) UsedHeight = y + figure.Height;
            }

            return new Fitness(UsedWidth * UsedHeight, MeasureSkyline());
        }

        /// <summary>Решение, полученное последним вызовом <see cref="Decode"/></summary>
        public Packing CreatePacking()
        {
            var placements = new List<Placement>(figures.Length);
            for (int i = 0; i < figures.Length; i++)
                placements.Add(new Placement(figures[i], xs[i], ys[i]));

            return new Packing(placements);
        }

        private void Reset(int width)
        {
            Array.Clear(grid, 0, touchedRows * words);
            Array.Clear(lowestRow);

            touchedRows = 0;
            stripWidth = width;
            UsedWidth = 0;
            UsedHeight = 0;
        }

        private void Place(int w, int h, out int x, out int y)
        {
            int key = w * (maxFigureHeight + 1) + h;

            for (int row = lowestRow[key]; ; row++)
            {
                EnsureRows(row + h);

                int start = row * words;
                for (int i = 0; i < words; i++)
                {
                    ulong occupied = grid[start + i];
                    for (int k = 1; k < h; k++)
                        occupied |= grid[start + k * words + i];
                    free[i] = ~occupied;
                }

                MaskToStripWidth();
                for (int k = 1; k < w; k++)
                    AndShiftedRight();

                int bit = LowestSetBit();
                if (bit >= 0)
                {
                    lowestRow[key] = row;
                    Occupy(bit, row, w, h);
                    x = bit;
                    y = row;
                    return;
                }
            }
        }

        private void EnsureRows(int count)
        {
            if (count > allocatedRows)
            {
                allocatedRows = Math.Max(count, 2 * allocatedRows);
                Array.Resize(ref grid, allocatedRows * words);
            }

            if (count > touchedRows)
                touchedRows = count;
        }

        /// <summary>Сбрасывает биты, выходящие за правую границу полосы</summary>
        private void MaskToStripWidth()
        {
            for (int i = 0; i < words; i++)
            {
                int rest = stripWidth - i * BitsPerWord;
                if (rest <= 0)
                    free[i] = 0;
                else if (rest < BitsPerWord)
                    free[i] &= (1UL << rest) - 1;
            }
        }

        /// <summary>
        /// free = free и (free >> 1) для всей строки целиком. После w-1 вызовов
        /// в маске остаются только позиции, начиная с которых свободны w клеток.
        /// </summary>
        private void AndShiftedRight()
        {
            for (int i = 0; i < words; i++)
            {
                ulong shifted = free[i] >> 1;
                if (i + 1 < words)
                    shifted |= free[i + 1] << (BitsPerWord - 1);
                free[i] &= shifted;
            }
        }

        private int LowestSetBit()
        {
            for (int i = 0; i < words; i++)
                if (free[i] != 0)
                    return i * BitsPerWord + BitOperations.TrailingZeroCount(free[i]);

            return -1;
        }

        private void Occupy(int x, int y, int w, int h)
        {
            for (int k = 0; k < h; k++)
            {
                int start = (y + k) * words;
                int bit = x;
                int rest = w;

                while (rest > 0)
                {
                    int offset = bit % BitsPerWord;
                    int take = Math.Min(rest, BitsPerWord - offset);
                    ulong mask = take == BitsPerWord ? ulong.MaxValue : ((1UL << take) - 1) << offset;

                    grid[start + bit / BitsPerWord] |= mask;
                    bit += take;
                    rest -= take;
                }
            }
        }

        /// <summary>
        /// Сумма высот столбцов упаковки.
        /// </summary>
        private int MeasureSkyline()
        {
            Array.Clear(seen);
            int sum = 0;

            for (int row = UsedHeight - 1; row >= 0; row--)
            {
                int start = row * words;
                for (int i = 0; i < words; i++)
                {
                    ulong topmost = grid[start + i] & ~seen[i];
                    if (topmost == 0)
                        continue;

                    sum += BitOperations.PopCount(topmost) * (row + 1);
                    seen[i] |= topmost;
                }
            }

            return sum;
        }
    }
}
