using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("CWJ.UnityDevToolSetup.LitMotion.Editor")]

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// 게이지 안의 원형 회전 표시
    /// LitMotion이 설치되어 있으면 LitMotion이, 없으면 시각이 각도를 정함
    /// </summary>
    internal static class WaitSpinner
    {
        private const int TextureSize = 64;

        /// <summary>
        /// 시작 각도와 각도를 받을 콜백을 넘기면 회전을 시작하고, 취소하는 함수를 돌려줌
        /// LitMotion이 없으면 null
        /// </summary>
        internal static Func<float, Action<float>, Action> PlayMotion;

        private static Action _cancelMotion;
        private static float _angle;
        private static Texture2D _ring;

        internal static void Play()
        {
            if (_cancelMotion == null && PlayMotion != null)
            {
                _angle = WaitState.GetSpinAngle();
                _cancelMotion = PlayMotion(_angle, angle => _angle = angle);
            }
        }

        internal static void Stop()
        {
            _cancelMotion?.Invoke();
            _cancelMotion = null;
            if (_ring)
            {
                UnityEngine.Object.DestroyImmediate(_ring);
            }
        }

        /// <summary>
        /// Repaint 이벤트에서만 호출할 것
        /// </summary>
        /// <param name="rect">회전 표시를 그릴 정사각형</param>
        /// <param name="color">띠의 색</param>
        internal static void Draw(Rect rect, Color color)
        {
            if (!_ring)
            {
                _ring = CreateRing();
            }
            var matrix = GUI.matrix;
            var previousColor = GUI.color;
            GUIUtility.RotateAroundPivot(_cancelMotion == null ? WaitState.GetSpinAngle() : _angle, rect.center);
            GUI.color = color;
            GUI.DrawTexture(rect, _ring);
            GUI.color = previousColor;
            GUI.matrix = matrix;
        }

        private static Texture2D CreateRing()
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    //Texture의 첫 줄은 맨 아래
                    int row = TextureSize - 1 - y;
                    pixels[row * TextureSize + x] = new Color(1, 1, 1, WaitState.GetSpinnerAlpha(x, y, TextureSize));
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
