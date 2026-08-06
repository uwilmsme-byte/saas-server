using Hubone.Shared.Dto;

namespace Hubone.Updater.Services;

/// <summary>Updater가 진행 상태를 알리는 통로. 실제 구현은 로컬 파일에 기록하고, Local Agent가 관찰해 중앙에 전달한다.</summary>
public interface IUpdateProgressReporter
{
    void Report(UpdateProgressState state);
}
