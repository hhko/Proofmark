namespace Arith; public static class Calc { public static int Add(int a, int b) => a + b; }
public sealed class Saver { public Saver(string p) { System.IO.File.Delete(p); } public Saver(System.Data.Common.DbConnection c) { c.Open(); } }
public static class Lazy { public static readonly System.Action<string> Go = p => System.IO.File.WriteAllText(p, "bad"); }
