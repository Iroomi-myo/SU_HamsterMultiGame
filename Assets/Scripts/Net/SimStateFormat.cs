namespace Assets.Scripts
{
    // SimStateCodec의 바이트 형식(DP D-80).
    public enum SimStateFormat
    {
        Compact,   // 값만. 스냅샷·해시(같은 빌드끼리)
        Tagged,    // 필드마다 이름표·길이. 저장 파일(빌드가 바뀌어도 읽는다)
    }
}
