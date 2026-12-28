using Hub;using System.Runtime.CompilerServices;
namespace Stg;
public sealed record Twice(int Value);public sealed record Thrice(int Value);
public static class Rules{
 public static int Double(int a)=>2*a;
 public static int Triple(int a)=>3*a;
 public static int Fast(int a)=>a*a;
 public static int Slow(int a){var s=0;for(var i=0;i<a;i++)s+=a;return s;}
}
public interface IRepo{int Triple(int a);}
public sealed class Repo:IRepo{public int Triple(int a)=>3*a;}
public static class Services{public static IRepo Repo()=>new Repo();}
public sealed class TwiceHandler:IHandle<Twice,int>{public int Handle(Twice r)=>Rules.Double(r.Value);}
public static class Boot{
 public static Host Build(){var h=new Host();h.Bus.Add<Twice,int>(new TwiceHandler());h.Bus.Add<Thrice,int>(r=>Services.Repo().Triple(r.Value));return h;}
 public static void Prepare(string path)=>File.WriteAllText(path,"0");
}
public static class Notes{
 public static void Write(string path,int value)=>File.WriteAllText(path,value.ToString());
 public static int Read(string path)=>int.Parse(File.ReadAllText(path));
}
static class Registration{[ModuleInitializer] internal static void Register()=>Maps.Register("double",static a=>Rules.Double(a));}
