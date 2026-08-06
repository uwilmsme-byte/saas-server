using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Hubone.ControlPlane.Infrastructure.Persistence;

/// <summary>
/// `dotnet ef migrations add` 등을 Api 호스트 기동 없이 실행하기 위한 design-time factory.
/// 연결 문자열은 CONTROLPLANE_DB_CONNECTION 환경변수 또는 로컬 기본값을 사용한다(이 값으로 실제 접속하지 않음).
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ControlPlaneDbContext>
{
    public ControlPlaneDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CONTROLPLANE_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=hubone_control_plane;Username=hubone;Password=hubone_dev_password";

        var optionsBuilder = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new ControlPlaneDbContext(optionsBuilder.Options);
    }
}
