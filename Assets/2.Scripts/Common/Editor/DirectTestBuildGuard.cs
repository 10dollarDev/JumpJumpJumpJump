#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace JumpJumpJumpJump.Networking.Editor
{
    // 직접 연결 테스트 코드가 일반 출시 빌드에 들어가는 실수를 차단합니다.
    public sealed class DirectTestBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
#if JJJJ_DIRECT_TEST
            if ((report.summary.options & BuildOptions.Development) == 0)
                throw new BuildFailedException(
                    "직접 연결 테스트는 Development Build로 만드세요. Steam 출시 프로필에서는 JJJJ_DIRECT_TEST를 제거하세요.");
#endif
        }
    }
}
#endif
