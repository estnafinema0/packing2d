using System;

namespace Packing2D
{
    /// <summary>
    /// Приспособленность экземпляра решения. 
    /// Area
    /// Skyline
    /// </summary>
    internal readonly record struct Fitness(int Area, int Skyline) : IComparable<Fitness>
    {
        public int CompareTo(Fitness other)
        {
            int byArea = Area.CompareTo(other.Area);
            return byArea != 0 ? byArea : Skyline.CompareTo(other.Skyline);
        }

        public static bool operator <(Fitness a, Fitness b) => a.CompareTo(b) < 0;
        public static bool operator >(Fitness a, Fitness b) => a.CompareTo(b) > 0;
        public static bool operator <=(Fitness a, Fitness b) => a.CompareTo(b) <= 0;
        public static bool operator >=(Fitness a, Fitness b) => a.CompareTo(b) >= 0;
    }
}
