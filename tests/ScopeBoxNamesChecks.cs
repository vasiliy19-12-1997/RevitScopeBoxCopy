using System;
using System.Linq;

namespace RevitScopeBoxCopy
{
    internal static class ScopeBoxNamesChecks
    {
        private static void Main()
        {
            var names = new ScopeBoxNames(new[] { "Корпус А", "Корпус А (копия)", "Корпус А (копия 3)" });

            Expect("Корпус Б", names.Reserve("Корпус Б"));
            Expect("Корпус Б (копия)", names.Reserve("Корпус Б"));
            Expect("корпус б (копия 2)", names.Reserve("корпус б"));
            Expect("Корпус А (копия 2)", names.Reserve("Корпус А"));
            Expect("Корпус А (копия 4)", names.Reserve("Корпус А"));
            Expect("Корпус 1", ScopeBoxNames.Suggest("Область 1", "SKUG-26_PP_AR_K1_fsd_V3.rvt [ID 32]", null));
            Expect("Корпус 8, секция 2А", ScopeBoxNames.Suggest("Секция 2а", "SKUG-26_PP_AR_К8_fsd_V3.rvt", null));
            Expect("Корпус 10", ScopeBoxNames.Suggest("Корпус №10", "SKUG-26_PP_AR_K1_fsd_V3.rvt", "2"));
            Expect("Корпус 3", ScopeBoxNames.Suggest("Область 1", "Площадка.rvt", "3"));
            Expect("Секция 5", ScopeBoxNames.Suggest("Область 1", "АР_Секц.5.rvt", null));
            Expect("Корпус 2, секция 3", ScopeBoxNames.Suggest("Область 1", "АР_К2_С3.rvt", null));
            Expect("Общая область", ScopeBoxNames.Suggest("Общая область", "VSK1_Тест.rvt", null));

            double angle = 35 * Math.PI / 180;
            var origin = new ScopePoint(0, 0, 0);
            var shift = new ScopePoint(1175, -1057, 32);
            ScopeBoxOutline aligned = Box(12, 8, 9, 0, origin);
            ScopeBoxOutline linked = Box(12, 8, 9, angle, shift, reverseEdges: true);
            Check(!aligned.MatchesPosition(linked), "Uncorrected copy must not pass the corner check.");
            Check(Math.Abs(aligned.RotationTo(linked) - angle) < 1e-10, "Lost rotation must be recovered with reversed edge order.");
            Check(((linked.Center - aligned.Center) - shift).LengthSquared < 1e-16, "Shift must include the link elevation.");
            Check(Box(12, 8, 9, angle, shift).MatchesPosition(linked), "Corrected copy must match all transformed corners.");
            Check(!Box(12, 8, 9, angle, shift + new ScopePoint(0, 0, 0.01)).MatchesPosition(linked), "Incorrect elevation must be rejected.");
            Check(Math.Abs(Box(12, 8, 9, angle, origin).RotationTo(linked)) < 1e-10, "A copy with the right angle only needs translation.");
            Check(Math.Abs(Box(12, 12, 9, 0, origin).RotationTo(Box(12, 12, 9, 2 * angle, shift)) - (2 * angle - Math.PI / 2)) < 1e-10,
                "Square boxes must use the smallest equivalent turn.");
            CheckThrows(() => aligned.RotationTo(Box(12, 9, 9, angle, shift)));
            CheckThrows(() => aligned.RotationTo(Box(12, 8, 10, angle, shift)));

            Console.WriteLine("12 naming checks and 9 geometry checks passed.");
        }

        private static ScopeBoxOutline Box(double width, double depth, double height, double angle, ScopePoint center, bool reverseEdges = false)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            var vertices = new ScopePoint[8];
            for (int index = 0; index < vertices.Length; index++)
            {
                double x = (index & 1) == 0 ? -width / 2 : width / 2;
                double y = (index & 2) == 0 ? -depth / 2 : depth / 2;
                double z = (index & 4) == 0 ? -height / 2 : height / 2;
                vertices[index] = center + new ScopePoint(x * cos - y * sin, x * sin + y * cos, z);
            }

            var edges = from index in Enumerable.Range(0, 8)
                        from axis in new[] { 1, 2, 4 }
                        where (index & axis) == 0
                        select (vertices[index], vertices[index | axis]);
            return new ScopeBoxOutline(reverseEdges ? edges.Reverse().Select(edge => (edge.Item2, edge.Item1)) : edges);
        }

        private static void CheckThrows(Action action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException)
            {
                return;
            }

            throw new InvalidOperationException("Geometry with different dimensions must be rejected.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void Expect(string expected, string actual)
        {
            if (actual != expected)
                throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }
}
