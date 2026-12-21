namespace Assets.Scripts
{
    // 빌드 종류(DP GameEdition의 자리). 데모 빌드를 나누면 DP처럼 Scripting Define으로 Name을 가른다.
    public sealed class GameEdition
    {
        public static string Name => "full";   // 접속 승인·로비 버전에 붙인다
        public static string AppVersion => UnityEngine.Application.version + "/" + Name;
    }
}
