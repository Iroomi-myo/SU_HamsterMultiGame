using System;

namespace Assets.Scripts
{
    // 판 상태의 필드 이름을 바꿀 때 옛 이름을 단다(DP D-80). 저장 파일(SimStateCodec Tagged)에서 옛 이름으로 저장된 값을 이 필드로 읽는다.
    // 예: [FormerlySavedAs("Hp")] public float Health;
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class FormerlySavedAsAttribute : Attribute
    {
        public string OldName;

        public FormerlySavedAsAttribute(string oldName)
        {
            OldName = oldName;
        }
    }
}
