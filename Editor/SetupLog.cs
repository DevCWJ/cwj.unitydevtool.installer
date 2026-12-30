using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// Installer 창에 보여 주는 진행 로그
    /// SessionState에 남겨 domain reload 뒤에도 이어서 표시
    /// SessionState를 쓰므로 main thread에서만 호출할 것
    /// </summary>
    internal static class SetupLog
    {
        private const string Key = "CWJ.UnityDevToolSetup.Log";
        private const int MaxLines = 200;
        private static List<string> _lines;

        /// <summary>
        /// 줄이 추가될 때마다 증가, 창이 다시 그릴 시점을 판단할 때 사용
        /// </summary>
        internal static int Version { get; private set; }

        internal static string Text => SessionState.GetString(Key, "");

        internal static void Add(string message)
        {
            _lines ??= Text.Split('\n').Where(line => line.Length > 0).ToList();
            string time = DateTime.Now.ToString("HH:mm:ss");
            foreach (string line in message.Split('\n'))
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    _lines.Add(time + "  " + line.TrimEnd());
                }
            }
            if (_lines.Count > MaxLines)
            {
                _lines.RemoveRange(0, _lines.Count - MaxLines);
            }
            SessionState.SetString(Key, string.Join("\n", _lines));
            Version++;
        }

        /// <summary>
        /// 실패를 남김, Console에도 Error로 표시
        /// </summary>
        /// <param name="message">실패 원인</param>
        internal static void AddError(string message)
        {
            Add("실패 : " + message);
            Debug.LogError("[UnityDevTool Installer] " + message);
        }
    }
}
