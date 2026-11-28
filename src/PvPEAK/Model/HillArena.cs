using System;

namespace PvPEAK.Model;

// World-space contours recorded in Airport with PvPEAK.ContourTool.
internal static class HillArena
{
    internal const string Scene = "Airport";
    internal const double SummitHeight = 13.82164;
    internal readonly struct Point
    {
        internal readonly double X, Y, Z;
        internal Point(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    internal static readonly Point[] Spawn = {
        new(0.03771877, 1.141495, 68.24575043), new(7.06409931, 1.141495, 75.62204742),
        new(13.87054443, 1.141495, 68.34734344), new(9.37368202, 1.141494, 62.22003937),
        new(4.76175785, 1.141494, 62.29974365)
    };
    internal static readonly Point[] Summit = {
        new(10.42405796, 13.84580421, 68.89054871), new(10.26631927, 13.84773159, 65.76466370),
        new(7.78364563, 13.79965782, 63.80151367), new(4.16216087, 13.82047653, 64.19105530),
        new(4.84141970, 13.79452896, 69.40116119)
    };

    internal static Point SpawnAt(int index, int count)
    {
        if (count <= 0 || index < 0 || index >= count) throw new ArgumentOutOfRangeException();
        double perimeter = 0;
        for (int i = 0; i < Spawn.Length; i++) perimeter += Distance(Spawn[i], Spawn[(i + 1) % Spawn.Length]);
        double remaining = perimeter * index / count;
        for (int i = 0; i < Spawn.Length; i++)
        {
            Point a = Spawn[i], b = Spawn[(i + 1) % Spawn.Length];
            double length = Distance(a, b);
            if (remaining <= length || i == Spawn.Length - 1)
            {
                double t = length > 0 ? remaining / length : 0;
                return new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
            }
            remaining -= length;
        }
        return Spawn[0];
    }

    // Inverse scaling about the polygon centroid tests the requested 1.05x shape
    // without modifying the recorded spawn contour.
    internal static bool IsOnSummit(double x, double y, double z)
    {
        if (y < SummitHeight - 0.5 || y > SummitHeight + 1) return false;
        double twiceArea = 0, cx = 0, cz = 0;
        for (int i = 0; i < Summit.Length; i++)
        {
            Point a = Summit[i], b = Summit[(i + 1) % Summit.Length];
            double cross = a.X * b.Z - b.X * a.Z;
            twiceArea += cross; cx += (a.X + b.X) * cross; cz += (a.Z + b.Z) * cross;
        }
        cx /= 3 * twiceArea; cz /= 3 * twiceArea;
        x = cx + (x - cx) / 1.05; z = cz + (z - cz) / 1.05;
        bool inside = false;
        for (int i = 0, j = Summit.Length - 1; i < Summit.Length; j = i++)
        {
            Point a = Summit[i], b = Summit[j];
            if ((a.Z > z) != (b.Z > z) && x < (b.X - a.X) * (z - a.Z) / (b.Z - a.Z) + a.X)
                inside = !inside;
        }
        return inside;
    }

    private static double Distance(Point a, Point b)
    {
        double x = b.X - a.X, z = b.Z - a.Z;
        return Math.Sqrt(x * x + z * z);
    }
}
