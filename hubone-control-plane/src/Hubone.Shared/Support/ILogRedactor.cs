namespace Hubone.Shared.Support;

/// <summary>
/// 로그 텍스트에서 개인정보/비밀값을 마스킹하는 순수 함수 인터페이스. 구현체는 파일 I/O나
/// 네트워크를 전혀 건드리지 않는다 — 입력 문자열을 받아 마스킹된 문자열만 반환한다.
/// </summary>
public interface ILogRedactor
{
    RedactionResult Redact(string input, RedactionPolicy policy);
}
