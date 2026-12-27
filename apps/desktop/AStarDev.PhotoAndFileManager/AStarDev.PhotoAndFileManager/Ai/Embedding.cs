using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>Unit-length embedding vectors: made, compared and stored as half-precision bytes, which halves their size and loses nothing a similarity needs.</summary>
internal static class Embedding
{
    /// <summary>Scales <paramref name="vector"/> in place to unit length and returns it.</summary>
    public static float[] Normalise(float[] vector)
    {
        var length = TensorPrimitives.Norm<float>(vector);
        if (length > 0) TensorPrimitives.Divide(vector, length, vector);

        return vector;
    }

    /// <summary>The cosine similarity of two unit-length vectors: 1 for the same direction, 0 for unrelated.</summary>
    public static float Similarity(ReadOnlySpan<float> first, ReadOnlySpan<float> second) => TensorPrimitives.Dot(first, second);

    /// <summary>Stores <paramref name="vector"/> as half-precision floats.</summary>
    public static byte[] ToBytes(ReadOnlySpan<float> vector)
    {
        var halves = new Half[vector.Length];
        TensorPrimitives.ConvertToHalf(vector, halves);

        return MemoryMarshal.AsBytes(halves.AsSpan()).ToArray();
    }

    /// <summary>Reads a vector stored by <see cref="ToBytes"/>.</summary>
    public static float[] FromBytes(byte[] stored)
    {
        var vector = new float[stored.Length / 2];
        TensorPrimitives.ConvertToSingle(MemoryMarshal.Cast<byte, Half>(stored), vector);

        return vector;
    }
}
