using System;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace LibrarySelfTest;

internal static class VectorCalls
{
    public static void Run()
    {
        Results.Add("Vector2 length", () => Results.Round(new Vector2(3, 4).Length()));
        Results.Add("Vector2 normalize", () => Results.Round(Vector2.Normalize(new Vector2(3, 4)).Y));
        Results.Add("Vector2 rotate",
            () => Results.Round(Vector2.Transform(new Vector2(1, 0), Matrix3x2.CreateRotation(1)).X));
        Results.Add("Vector3 dot", () => Vector3.Dot(new Vector3(1, 2, 3), new Vector3(4, 5, 6)));
        Results.Add("Vector3 cross", () => Vector3.Cross(Vector3.UnitX, Vector3.UnitY).Z);
        Results.Add("Vector3 lerp", () => Vector3.Lerp(Vector3.Zero, new Vector3(2, 4, 6), 0.5f).Z);
        Results.Add("Vector3 distance", () => Results.Round(Vector3.Distance(Vector3.One, new Vector3(2, 3, 4))));
        Results.Add("Vector3 min max",
            () => (Vector3.Min(new Vector3(1, 5, 3), new Vector3(4, 2, 6)) + Vector3.Max(Vector3.One, Vector3.Zero)).Y);
        Results.Add("Vector4 arithmetic", () => (new Vector4(1, 2, 3, 4) * 2 - Vector4.One).W);
        Results.Add("Vector4 equality", () => new Vector4(1, 2, 3, 4) == new Vector4(1, 2, 3, 4));
        Results.Add("Matrix4x4 multiply", () => (Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(1, 2, 3)).M43);
        Results.Add("Matrix4x4 transform",
            () => Vector3.Transform(new Vector3(1, 2, 3), Matrix4x4.CreateTranslation(1, 2, 3)).Z);
        Results.Add("Matrix4x4 invert",
            () => Matrix4x4.Invert(Matrix4x4.CreateScale(4),
                out Matrix4x4 inverse) ? Results.Round(inverse.M11) : "none");
        Results.Add("Matrix4x4 perspective",
            () => Results.Round(Matrix4x4.CreatePerspectiveFieldOfView(1, 1.5f, 0.1f, 100).M33));
        Results.Add("Quaternion rotate",
            () => Results.Round(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1)).Z));
        Results.Add("Quaternion slerp",
            () => Results.Round(Quaternion.Slerp(Quaternion.Identity, Quaternion.CreateFromYawPitchRoll(1, 0, 0), 0.5f)
                .Y));
        Results.Add("Plane dot", () => Plane.DotCoordinate(new Plane(0, 1, 0, 5), Vector3.One));
        Results.Add("Vector of T add", () => (new Vector<int>(3) + new Vector<int>(4))[0]);
        Results.Add("Vector of T sum", () => Vector.Sum(Vector<int>.One) == Vector<int>.Count);
        Results.Add("Vector128 add", () => (Vector128.Create(1, 2, 3, 4) + Vector128.Create(10)).GetElement(2));
        Results.Add("Vector128 float", () => Vector128.Sum(Vector128.Create(1f, 2f, 3f, 4f)));
        Results.Add("Vector256 add", () => (Vector256.Create(1L) + Vector256.Create(2L)).GetElement(3));
        Results.Add("Complex multiply", () => (new Complex(1, 2) * new Complex(3, 4)).Real);
        Results.Add("BigInteger multiply", () => BigInteger.Multiply(long.MaxValue, long.MaxValue).ToString());
        Results.Add("BigInteger parse", () => (BigInteger.Parse("123456789012345678901234567890") % 97).ToString());
    }
}
