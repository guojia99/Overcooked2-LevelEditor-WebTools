using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BitStream;
using CustomStub;
using GameModes.Horde;

internal static class ScoreCodecChecks
{
    private delegate bool WritePrefix(ref TeamScoreStats score, BitStreamWriter writer);
    private delegate bool ReadPrefix(ref TeamScoreStats score, BitStreamReader reader, ref bool result);
    private static int s_checks;
    private static void Check(bool condition, string message)
    {
        s_checks++;
        if (!condition) throw new Exception("Score codec: " + message);
    }

    internal static void Run()
    {
        HordeSuperRuntime.OnSceneChanged();
        HordeSuperScoreCodec.Initialise(typeof(TeamScoreStats));
        var writeMethod = HordeSuperScoreCodec.SerialisePrefix;
        var readMethod = HordeSuperScoreCodec.DeserialisePrefix;
        Check(writeMethod.DeclaringType.Assembly.IsDynamic && readMethod.DeclaringType == writeMethod.DeclaringType,
            "prefixes are baked TypeBuilder static methods with executable IL");
        Check(writeMethod.ReturnType == typeof(bool) && readMethod.ReturnType == typeof(bool)
            && writeMethod.GetParameters()[0].ParameterType == typeof(TeamScoreStats).MakeByRefType()
            && readMethod.GetParameters()[0].ParameterType == typeof(TeamScoreStats).MakeByRefType(), "strong score byref signatures");
        Check(writeMethod.GetParameters()[0].Name == "__instance" && readMethod.GetParameters()[0].Name == "__instance"
            && writeMethod.GetParameters()[1].Name == "__0" && readMethod.GetParameters()[1].Name == "__0"
            && readMethod.GetParameters()[2].Name == "__result", "Harmony injection names");
        Check(writeMethod.GetParameters()[1].ParameterType == typeof(BitStreamWriter)
            && readMethod.GetParameters()[1].ParameterType == typeof(BitStreamReader)
            && readMethod.GetParameters()[2].ParameterType == typeof(bool).MakeByRefType(), "exact stream/result signatures");
        var write = (WritePrefix)Delegate.CreateDelegate(typeof(WritePrefix), writeMethod);
        var read = (ReadPrefix)Delegate.CreateDelegate(typeof(ReadPrefix), readMethod);
        var native = new TeamScoreStats { TotalHealth = 300, TotalMoneyEarned = 1000000, TotalMoneySpent = 12345, TotalEnemiesDefeated = 363 };
        var nativeWriter = new BitStreamWriter();
        native.Serialise(nativeWriter);
        var nativeRead = new TeamScoreStats();
        Check(nativeRead.Deserialise(new BitStreamReader(nativeWriter.Bits)) && nativeRead.TotalEnemiesDefeated == 107,
            "unmodified native source reproduces 363 -> 107 eight-bit wrap");
        Check(nativeWriter.Bits.Count == 44 && nativeRead.TotalHealth == 44, "unmodified native field widths reproduced");
        foreach (var defeated in new[] { 255, 256, 363, 1000000, int.MaxValue, int.MinValue, -1 })
        {
            HordeSuperScoreCodec.SetActive(true);
            var source = new TeamScoreStats { TotalHealth = 1000000, TotalMoneyEarned = int.MaxValue,
                TotalMoneySpent = 1234567, TotalEnemiesDefeated = defeated };
            var writer = new BitStreamWriter();
            Check(!write(ref source, writer), "active write skips native for " + defeated);
            Check(writer.Widths.Count == 4 && writer.Bits.Count == 128 && writer.Values[0] == 1000000U
                && writer.Values[1] == int.MaxValue && writer.Values[2] == 1234567U && writer.Values[3] == unchecked((uint)defeated),
                "four 32-bit values in native field order for " + defeated);
            foreach (var width in writer.Widths) Check(width == 32, "write width is 32");
            var reader = new BitStreamReader(writer.Bits);
            var destination = new TeamScoreStats { TotalHealth = -7, TotalMoneyEarned = -8, TotalMoneySpent = -9, TotalEnemiesDefeated = -10 };
            var result = false;
            Check(!read(ref destination, reader, ref result) && result, "active read skips native and returns success for " + defeated);
            Check(destination.TotalHealth == source.TotalHealth && destination.TotalMoneyEarned == source.TotalMoneyEarned
                && destination.TotalMoneySpent == source.TotalMoneySpent && destination.TotalEnemiesDefeated == defeated,
                "IL writes caller's original struct without boxing for " + defeated);
            Check(reader.Position == 128 && reader.Widths.Count == 4, "read consumes exactly 128 bits");
            foreach (var width in reader.Widths) Check(width == 32, "read width is 32");
        }
        HordeSuperScoreCodec.SetActive(false);
        var untouched = native;
        var nativeResult = false;
        Check(write(ref untouched, null) && read(ref untouched, null, ref nativeResult) && !nativeResult
            && untouched.TotalEnemiesDefeated == 363 && untouched.TotalHealth == 300, "inactive falls through before touching streams/score/result");
        var fallbackWriter = new BitStreamWriter();
        if (write(ref native, fallbackWriter)) native.Serialise(fallbackWriter);
        var fallbackReader = new BitStreamReader(fallbackWriter.Bits);
        var fallback = new TeamScoreStats();
        if (read(ref fallback, fallbackReader, ref nativeResult)) nativeResult = fallback.Deserialise(fallbackReader);
        Check(nativeResult && fallbackWriter.Bits.Count == 44 && fallback.TotalEnemiesDefeated == 107, "inactive dispatch retains original wire format");
        HordeSuperScoreCodec.Initialise(typeof(TeamScoreStats));
        Check(ReferenceEquals(writeMethod, HordeSuperScoreCodec.SerialisePrefix), "same identity reuses generated methods");
        var alternate = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("OtherScoreHost"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("OtherScoreHost").DefineType(typeof(TeamScoreStats).FullName,
                TypeAttributes.Public | TypeAttributes.Sealed, typeof(ValueType)).CreateType();
        var rejected = false;
        try { HordeSuperScoreCodec.Initialise(alternate); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "same full name from a different assembly cannot reuse cached IL");
        HordeSuperScoreCodec.SetActive(true);
        HordeSuperRuntime.OnSceneChanged();
        Check(write(ref native, null), "runtime cleanup disables generated gate even before unpatch");
        Console.WriteLine("PASS ScoreCodec: " + s_checks + " assertions; real emitted IL + typed ref delegates + unchanged native TeamScoreStats source; 255/256/363/1000000 and signed boundaries roundtrip.");
    }
}

// Only the external stream transport is doubled; score methods compile verbatim
// from the read-only host source. Overloads catch accidental loose API binding.
namespace BitStream
{
    public class BitStreamWriter
    {
        public readonly List<bool> Bits = new List<bool>();
        public readonly List<int> Widths = new List<int>();
        public readonly List<uint> Values = new List<uint>();
        public void Write(uint value, int width)
        {
            Widths.Add(width); Values.Add(value);
            for (int bit = 0; bit < width; bit++) Bits.Add((value & (1U << bit)) != 0);
        }
        public void Write(int value, int width) { throw new Exception("Wrong Write overload"); }
        public void Write(uint value) { throw new Exception("Wrong Write overload"); }
    }
    public class BitStreamReader
    {
        private readonly List<bool> m_bits;
        public int Position;
        public readonly List<int> Widths = new List<int>();
        public BitStreamReader(List<bool> bits) { m_bits = bits; }
        public uint ReadUInt32(int width)
        {
            Widths.Add(width);
            uint value = 0;
            for (int bit = 0; bit < width; bit++) if (m_bits[Position++]) value |= 1U << bit;
            return value;
        }
        public uint ReadUInt32() { throw new Exception("Wrong ReadUInt32 overload"); }
    }
}
namespace Team17.Online.Multiplayer.Messaging
{
    public interface Serialisable
    {
        void Serialise(BitStreamWriter writer);
        bool Deserialise(BitStreamReader reader);
    }
}
