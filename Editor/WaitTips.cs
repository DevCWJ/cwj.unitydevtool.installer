using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// 설치를 기다리는 동안 보여 줄 한 줄 상식
    /// WaitTips.csv를 쓰고, WaitTipsSource.json에 url이 있으면 그 시트의 목록으로 교체
    /// </summary>
    internal static class WaitTips
    {
        private const string TipsGuid = "5c433b1c38074730b2dc46637ef258e7";
        private const string SourceGuid = "f75e01015de3462b85f21e2750750194";
        private const string TipsKey = "CWJ.UnityDevToolSetup.WaitTips";
        private const string IndexKey = TipsKey + ".Index";
        private const string DownloadedKey = TipsKey + ".Downloaded";
        private const int TimeoutMs = 10000;

        private static string[] _tips;
        private static bool _isDownloading;

        [Serializable]
        private sealed class Source
        {
            public string url = "";
        }

        internal static int Count => Tips.Length;
        internal static int Index
        {
            get => Mathf.Clamp(SessionState.GetInt(IndexKey, 0), 0, Mathf.Max(0, Count - 1));
            set => SessionState.SetInt(IndexKey, value);
        }
        internal static string Current => Tips[Index];

        internal static void Move(int offset)
        {
            Index = (Index + offset + Count) % Count;
        }

        /// <summary>
        /// 시트에서 목록을 받음, Editor를 켠 뒤 한 번만 시도
        /// </summary>
        internal static async void Download()
        {
            if (_isDownloading || SessionState.GetBool(DownloadedKey, false))
            {
                return;
            }
            string json = ReadAsset(SourceGuid);
            string url = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<Source>(json)?.url;
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            _isDownloading = true;
            try
            {
                string csv = await Task.Run(() => Fetch(url.Trim()));
                var tips = Parse(csv);
                if (tips.Count == 0)
                {
                    throw new InvalidDataException("시트에 문장이 없습니다.");
                }
                Store(tips);
            }
            catch (Exception ex)
            {
                SetupLog.Add("상식 목록을 받지 못해 기본 목록을 사용합니다. " + ex.GetBaseException().Message);
            }
            SessionState.SetBool(DownloadedKey, true);
            _isDownloading = false;
        }

        private static string Fetch(string url)
        {
            var request = WebRequest.CreateHttp(url);
            request.Timeout = TimeoutMs;
            request.ReadWriteTimeout = TimeoutMs;
            using var response = request.GetResponse();
            //비공개 시트는 오류 대신 로그인 HTML을 보냄
            if (response.ContentType == null || !response.ContentType.StartsWith("text/csv", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("CSV가 아닙니다. 시트의 공유 설정을 확인하세요.");
            }
            using var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8);
            return reader.ReadToEnd();
        }

        /// <summary>
        /// 목록이 바뀌면 새 배열로 교체됨
        /// </summary>
        internal static string[] Tips
        {
            get
            {
                if (_tips != null)
                {
                    return _tips;
                }
                string saved = SessionState.GetString(TipsKey, "");
                if (saved.Length > 0)
                {
                    _tips = saved.Split('\n');
                }
                else
                {
                    Store(Parse(ReadAsset(TipsGuid)));
                }
                return _tips;
            }
        }

        private static void Store(List<string> tips)
        {
            var random = new System.Random();
            _tips = tips.OrderBy(_ => random.Next()).ToArray();
            SessionState.SetString(TipsKey, string.Join("\n", _tips));
            Index = 0;
        }

        private static string ReadAsset(string guid)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(guid));
            return asset ? asset.text : "";
        }

        /// <summary>
        /// 첫 줄은 제목으로 보고 건너뜀, 따옴표로 묶인 칸의 쉼표와 줄바꿈은 문장의 일부로 처리
        /// </summary>
        /// <param name="csv">CSV 전체 내용</param>
        /// <returns>첫 열의 문장 목록</returns>
        private static List<string> Parse(string csv)
        {
            var tips = new List<string>();
            var cell = new StringBuilder();
            bool isQuoted = false;
            bool isFirstColumn = true;
            bool isHeader = true;
            csv += "\n";
            for (int i = 0; i < csv.Length; i++)
            {
                char c = csv[i];
                //따옴표 안의 ""는 따옴표 한 글자
                bool isEscapedQuote = isQuoted && c == '"' && csv[i + 1] == '"';
                if (isEscapedQuote)
                {
                    i++;
                }
                if (c == '"' && !isEscapedQuote)
                {
                    isQuoted = !isQuoted;
                }
                else if (c == ',' && !isQuoted)
                {
                    isFirstColumn = false;
                }
                else if (c == '\n' && !isQuoted)
                {
                    string tip = cell.ToString().Trim();
                    if (!isHeader && tip.Length > 0)
                    {
                        tips.Add(tip);
                    }
                    cell.Clear();
                    isHeader = false;
                    isFirstColumn = true;
                }
                else if (isFirstColumn)
                {
                    cell.Append(c == '\n' || c == '\r' ? ' ' : c);
                }
            }
            return tips;
        }
    }
}
