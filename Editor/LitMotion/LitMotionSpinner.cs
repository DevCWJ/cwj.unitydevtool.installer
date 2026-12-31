using System;
using LitMotion;
using LitMotion.Editor;
using UnityEditor;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// WaitSpinner의 회전을 LitMotion으로 구동
    /// LitMotion 패키지가 있을 때만 컴파일됨
    /// </summary>
    [InitializeOnLoad]
    internal static class LitMotionSpinner
    {
        static LitMotionSpinner()
        {
            WaitSpinner.PlayMotion = Play;
        }

        private static Action Play(float from, Action<float> onAngle)
        {
            var handle = LMotion.Create(from, from + 360f, WaitState.SpinSeconds)
                .WithLoops(-1)
                .WithScheduler(EditorMotionScheduler.Update)
                .Bind(onAngle);
            return () => handle.TryCancel();
        }
    }
}
