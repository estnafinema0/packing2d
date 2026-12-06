namespace Packing2D
{
    /// <summary>
    /// Размещение фигуры на плоскост
    /// </summary>
    public readonly record struct Placement(Figure Figure, int X, int Y)
    {
        /// <summary>Координата правой границы (не включается в фигуру)</summary>
        public int Right => X + Figure.Width;

        /// <summary>Координата верхней границы (не включается в фигуру)</summary>
        public int Top => Y + Figure.Height;

        /// <summary>Пересекается ли фигура с другой фигурой</summary>
        public bool Intersects(Placement other) =>
            X < other.Right && other.X < Right && Y < other.Top && other.Y < Top;

        /// <summary>Типоразмер и координаты левой нижней вершины</summary>
        public override string ToString() => $"{Figure} @ ({X}, {Y})";
    }
}
