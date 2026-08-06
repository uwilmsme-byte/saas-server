using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// "자동 배포에 포함되는 DB migration은 backward-compatible해야 한다"는 규칙을 코드 검사로
/// 강제한다. 파괴적 연산(컬럼/테이블 삭제, NOT NULL 강제)이 자동 생성 migration에 등장하면
/// 이 테스트가 실패해 리뷰 시점에 바로 드러난다. 실제로 필요한 파괴적 변경은 expand/contract로
/// 나눠 별도 수동 승인 절차를 거쳐야 한다(README "자동 rollback 가능한 DB 정책" 참고).
/// </summary>
public class MigrationSafetyTests
{
    private static readonly string[] ForbiddenPatterns =
    {
        "migrationBuilder.DropColumn",
        "migrationBuilder.DropTable",
        "migrationBuilder.RenameColumn", // rename은 사실상 drop+add와 같은 파급력 — expand/contract로 다뤄야 함
    };

    [Fact]
    public void GeneratedMigrations_ContainNoDestructiveOperations()
    {
        var migrationsDirectory = FindMigrationsDirectory();
        var migrationFiles = Directory.GetFiles(migrationsDirectory, "*.cs")
            .Where(f => !f.EndsWith(".Designer.cs") && !f.EndsWith("ModelSnapshot.cs"))
            .ToList();

        Assert.NotEmpty(migrationFiles); // 이 테스트 자체가 잘못된 경로를 가리키고 있지 않은지 확인

        var violations = new List<string>();
        foreach (var file in migrationFiles)
        {
            // Down()은 이 migration 자체를 되돌리는 수동 도구용 코드라 DropTable/DropColumn이 나오는 게 정상이다
            // (런타임은 Database.Migrate()로 Up()만 자동 실행한다) — Up() 본문만 검사한다.
            var upBody = ExtractUpMethodBody(File.ReadAllText(file));
            foreach (var pattern in ForbiddenPatterns)
            {
                if (upBody.Contains(pattern, StringComparison.Ordinal))
                {
                    violations.Add($"{Path.GetFileName(file)} contains forbidden operation '{pattern}' in Up()");
                }
            }
        }

        Assert.True(violations.Count == 0, "Destructive migration operations found:\n" + string.Join('\n', violations));
    }

    private static string ExtractUpMethodBody(string fileContent)
    {
        const string upMarker = "protected override void Up(";
        const string downMarker = "protected override void Down(";

        var upStart = fileContent.IndexOf(upMarker, StringComparison.Ordinal);
        if (upStart < 0)
        {
            return string.Empty;
        }

        var downStart = fileContent.IndexOf(downMarker, upStart, StringComparison.Ordinal);
        return downStart > upStart ? fileContent[upStart..downStart] : fileContent[upStart..];
    }

    private static string FindMigrationsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Hubone.ControlPlane.sln")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("Could not locate repository root (Hubone.ControlPlane.sln) from test execution directory.");
        }

        return Path.Combine(dir.FullName, "src", "Hubone.ControlPlane.Infrastructure", "Persistence", "Migrations");
    }
}
