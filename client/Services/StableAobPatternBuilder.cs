using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>从地址周边内存生成结构型 AOB（数值位通配符，非运行时数值特征）。</summary>
public static class StableAobPatternBuilder
{
    public sealed record Candidate(string Pattern, int ValueOffset, int LiteralBytes);

    public static IEnumerable<Candidate> BuildCandidates(
        byte[] buffer,
        int valueOffsetInBuffer,
        GmeValueType valueType)
    {
        var valueSize = (int)GmeNative.GME_GetValueTypeSize(valueType);
        if (valueSize <= 0 || valueOffsetInBuffer < 0 ||
            valueOffsetInBuffer + valueSize > buffer.Length)
            yield break;

        foreach (var winSize in new[] { 16, 20, 24, 28, 32, 36, 40, 44, 48 })
        {
            if (winSize > buffer.Length) continue;

            var minStart = Math.Max(0, valueOffsetInBuffer - winSize + valueSize);
            var maxStart = Math.Min(valueOffsetInBuffer, buffer.Length - winSize);
            for (var winStart = minStart; winStart <= maxStart; winStart++)
            {
                var candidate = TryBuildWindow(buffer, winStart, winSize, valueOffsetInBuffer, valueSize);
                if (candidate != null)
                    yield return candidate;
            }
        }
    }

    private static Candidate? TryBuildWindow(
        byte[] buf,
        int start,
        int len,
        int valueOff,
        int valueSize)
    {
        var tokens = new List<string>(len);
        var literalCount = 0;
        for (var i = 0; i < len; i++)
        {
            var abs = start + i;
            if (abs >= valueOff && abs < valueOff + valueSize)
            {
                tokens.Add("??");
                continue;
            }

            var b = buf[abs];
            if (IsWildcardZeroRun(buf, abs, len, start))
            {
                tokens.Add("??");
                continue;
            }

            tokens.Add(b.ToString("X2"));
            literalCount++;
        }

        if (literalCount < 4 || literalCount * 2 < len)
            return null;

        var valueOffset = valueOff - start;
        return new Candidate(string.Join(" ", tokens), valueOffset, literalCount);
    }

  private static bool IsWildcardZeroRun(byte[] buf, int abs, int len, int start)
    {
        if (buf[abs] != 0) return false;
        var run = 1;
        for (var j = abs + 1; j < start + len && run < 4; j++)
        {
            if (buf[j] != 0) break;
            run++;
        }
        return run >= 4;
    }

    /// <summary>判断 pattern 是否为纯数值字面量（无通配符，重启后易失效）。</summary>
    public static bool IsValueLiteralPattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        var tokens = pattern.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;
        if (tokens.Any(t => t.Contains('?'))) return false;
        return tokens.Length <= 8;
    }

    public static bool PatternMatchesValueBytes(string pattern, byte[] valueBytes)
    {
        if (valueBytes.Length == 0) return false;
        var tokens = pattern.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != valueBytes.Length) return false;
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Contains('?')) return false;
            if (!byte.TryParse(tokens[i], System.Globalization.NumberStyles.HexNumber, null, out var b) ||
                b != valueBytes[i])
                return false;
        }
        return true;
    }
}
