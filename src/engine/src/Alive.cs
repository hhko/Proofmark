using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Proofmark;

/// <summary>
/// 지금 도는 property를 파일에 적는다(#273). 운영체제가 쓰기를 받아 두므로 프로세스가 어떻게 죽어도 남고, CLI는 그것만 빼고 다시 띄운다. 자리 하나는 <see cref="Size"/>바이트이고, 상태 한 바이트와
/// ID의 UTF-8이다. 첫 자리는 호스트가 일을 마쳤는지와, 지금까지 시작하고 끝낸 수(<see cref="ResultFormat.RunningCount"/>)다.
/// </summary>
internal static class Alive
{
    /// <summary>자리 하나의 크기와, 첫 바이트의 뜻. CLI가 같은 값으로 읽는다.</summary>
    internal const int Size = ResultFormat.RunningSize;

    static readonly SafeFileHandle? Marks = RunVariables.Get(ResultFormat.StubPlanVariable) is { Length: > 0 } plan
        ? File.OpenHandle(plan + ResultFormat.RunningSuffix, FileMode.Create, FileAccess.Write, FileShare.Read) : null;

    static readonly List<bool> Used = [true];
    static readonly Lock Gate = new();
    static long count;

    /// <summary>시작한다. 받은 자리를 <see cref="End"/>에 넘긴다.</summary>
    public static int Begin(string id)
    {
        if (Marks is null) return -1;
        int slot;
        lock (Gate)
        {
            slot = Used.IndexOf(false);
            if (slot < 0)
            {
                slot = Used.Count;
                Used.Add(true);
            }
            else
            {
                Used[slot] = true;
            }
        }

        Span<byte> bytes = stackalloc byte[Size];
        bytes.Clear();
        // 자리보다 긴 ID는 앞부분만 적힌다. CLI는 그것을 찾지 못하고, 하나씩 돌려 가린다.
        Encoding.UTF8.TryGetBytes(id, bytes[1..], out _);
        bytes[0] = ResultFormat.RunningNow;
        RandomAccess.Write(Marks, bytes, (long)slot * Size);
        Count(Marks);
        return slot;
    }

    public static void End(int slot)
    {
        if (Marks is null || slot < 0) return;
        RandomAccess.Write(Marks, [0], (long)slot * Size);
        Count(Marks);
        lock (Gate) Used[slot] = false;
    }

    /// <summary>그 자리의 property가 어떤 상태인지 적는다. 끊는 중이라고 적어 두면, 끊지 못해 호스트가 죽어도 CLI가 까닭을 안다.</summary>
    /// <param name="state"><see cref="ResultFormat.RunningNow"/>나 <see cref="ResultFormat.RunningCut"/>.</param>
    public static void Mark(int slot, byte state)
    {
        if (Marks is not null && slot >= 0) RandomAccess.Write(Marks, [state], (long)slot * Size);
    }

    /// <summary>둘이 함께 적으면 작은 수가 남을 수 있다. 달라지기만 하면 된다.</summary>
    static void Count(SafeFileHandle marks)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, Interlocked.Increment(ref count));
        RandomAccess.Write(marks, bytes, ResultFormat.RunningCount);
    }

    /// <summary>이 호스트가 할 일을 모두 마쳤다.</summary>
    public static void Finish()
    {
        if (Marks is not null) RandomAccess.Write(Marks, [ResultFormat.RunningDone], 0);
    }
}
