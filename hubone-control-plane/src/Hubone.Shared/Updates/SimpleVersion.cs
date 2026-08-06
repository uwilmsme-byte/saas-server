namespace Hubone.Shared.Updates;

/// <summary>
/// "major.minor.patch" 형태의 최소 버전 비교기. 사전릴리스/빌드 메타데이터가 있는 완전한 SemVer는
/// 다루지 않는다 — 이 시스템에서 필요한 건 "이 버전이 저 버전보다 같거나 높은가" 뿐이다.
/// </summary>
public readonly struct SimpleVersion : IComparable<SimpleVersion>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    public SimpleVersion(int major, int minor, int patch)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
    }

    public static bool TryParse(string? value, out SimpleVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var core = value.Split('-', '+')[0]; // pre-release/build suffix가 있으면 core만 사용
        var parts = core.Split('.');
        if (parts.Length is < 1 or > 3)
        {
            return false;
        }

        var numbers = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out numbers[i]))
            {
                return false;
            }
        }

        version = new SimpleVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    public int CompareTo(SimpleVersion other)
    {
        var majorCompare = Major.CompareTo(other.Major);
        if (majorCompare != 0) return majorCompare;
        var minorCompare = Minor.CompareTo(other.Minor);
        if (minorCompare != 0) return minorCompare;
        return Patch.CompareTo(other.Patch);
    }

    public static bool operator >=(SimpleVersion a, SimpleVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(SimpleVersion a, SimpleVersion b) => a.CompareTo(b) <= 0;
    public static bool operator >(SimpleVersion a, SimpleVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(SimpleVersion a, SimpleVersion b) => a.CompareTo(b) < 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    /// <summary>currentVersion이 minimumSupportedVersion 요구조건을 만족하는지. minimum이 없으면 항상 true.</summary>
    public static bool Satisfies(string? currentVersion, string? minimumSupportedVersion)
    {
        if (string.IsNullOrWhiteSpace(minimumSupportedVersion))
        {
            return true;
        }
        if (!TryParse(currentVersion, out var current) || !TryParse(minimumSupportedVersion, out var minimum))
        {
            // 버전 문자열을 해석할 수 없으면 안전하게 "충족하지 못함"으로 취급한다(설치 진행 금지).
            return false;
        }
        return current >= minimum;
    }
}
