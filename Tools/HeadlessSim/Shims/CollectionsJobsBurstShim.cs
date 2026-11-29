// Headless-only shims for Unity.Collections / Unity.Jobs / Unity.Burst.
// Jobs execute synchronously on the calling thread (deterministic). Not compiled inside Unity.
using System;

#if !UNITY_ENGINE_REFS
namespace Unity.Collections
{
    public enum Allocator { Invalid = 0, None = 1, Temp = 2, TempJob = 3, Persistent = 4 }
    public enum NativeArrayOptions { UninitializedMemory = 0, ClearMemory = 1 }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)] public sealed class ReadOnlyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)] public sealed class WriteOnlyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class NativeDisableParallelForRestrictionAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class NativeDisableContainerSafetyRestrictionAttribute : Attribute { }

    /// <summary>Reference-semantics array like the real NativeArray (copies share the buffer).</summary>
    public struct NativeArray<T> : IDisposable where T : struct
    {
        T[] m_Buffer;
        public NativeArray(int length, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory)
        { m_Buffer = new T[length]; }
        public NativeArray(T[] source, Allocator allocator) { m_Buffer = (T[])source.Clone(); }
        public int Length => m_Buffer?.Length ?? 0;
        public bool IsCreated => m_Buffer != null;
        public T this[int index]
        {
            get => m_Buffer[index];
            set => m_Buffer[index] = value;
        }
        public void CopyFrom(NativeArray<T> other) => Array.Copy(other.m_Buffer, m_Buffer, m_Buffer.Length);
        public void CopyFrom(T[] other) => Array.Copy(other, m_Buffer, m_Buffer.Length);
        public void CopyTo(T[] other) => Array.Copy(m_Buffer, other, m_Buffer.Length);
        public T[] ToArray() => (T[])m_Buffer.Clone();
        public void Dispose() { m_Buffer = null; }
    }

}

namespace Unity.Jobs
{
    public interface IJob { void Execute(); }
    public interface IJobParallelFor { void Execute(int index); }

    public struct JobHandle
    {
        public void Complete() { }
        public bool IsCompleted => true;
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b) => default;
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b, JobHandle c) => default;
    }

    public static class IJobExtensions
    {
        public static JobHandle Schedule<T>(this T job, JobHandle dependsOn = default) where T : struct, IJob { job.Execute(); return default; }
        public static void Run<T>(this T job) where T : struct, IJob { job.Execute(); }
    }

    public static class IJobParallelForExtensions
    {
        public static JobHandle Schedule<T>(this T job, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobParallelFor
        { for (int i = 0; i < arrayLength; i++) job.Execute(i); return default; }
        public static void Run<T>(this T job, int arrayLength) where T : struct, IJobParallelFor
        { for (int i = 0; i < arrayLength; i++) job.Execute(i); }
    }
}

#endif

namespace Unity.Burst
{
    public enum FloatMode { Default = 0, Strict = 1, Deterministic = 2, Fast = 3 }
    public enum FloatPrecision { Standard = 0, High = 1, Medium = 2, Low = 3 }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Assembly)]
    public sealed class BurstCompileAttribute : Attribute
    {
        public BurstCompileAttribute() { }
        public FloatMode FloatMode { get; set; }
        public FloatPrecision FloatPrecision { get; set; }
        public bool CompileSynchronously { get; set; }
    }
}
