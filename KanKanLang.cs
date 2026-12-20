// 한국어 전용 문구 도우미 (v1.9.7)
using System;

namespace KanKan
{
    internal static class L
    {
        internal static string Setting { get { return "ko"; } }
        internal static string Saved { get { return "ko"; } }
        internal static bool English { get { return false; } }
        internal static readonly string[] Modes = { "ko" };
        internal static void SaveSetting(string value) { }
        internal static string T(string ko) { return ko; }
        internal static string F(string koFormat, params object[] args)
        {
            if (koFormat == null) return null;
            if (args == null) args = new object[0];
            try { return String.Format(koFormat, args); }
            catch (FormatException) { return koFormat; }
        }
        internal static string Count(long n) { return n + "개"; }
        internal static string Ko(string shown) { return shown; }
    }
}
