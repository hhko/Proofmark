namespace Sw;
public struct Pair{public int A;public string B;}
public static class M{
 public static int Square(int a)=>a*a;
 public static void Remove(Dictionary<int,int> d,int k)=>d.Remove(k);
 public static int Try(int a){int r=0;try{if(a%2==0)throw new InvalidOperationException("x");r=a;}catch(InvalidOperationException e) when(e.Message=="x"){r=-a;}catch(Exception){r=7;}finally{r++;}return r;}
 public static int Sw(int a){switch(a%6){case 0:return 10;case 1:return 21;case 2:return 32;case 3:return 43;case 4:return 54;default:return 65;}}
 public static T Pick<T>(T a,T b,bool first){T t=first?a:b;return t;}
 public static Pair Make(int a){var p=new Pair{A=a,B=a+""};return p;}
 public static bool Div(int a,out int half){half=a/2;return a%2==0;}
 public static unsafe int Stack(int a){Span<int> s=stackalloc int[4];for(int i=0;i<4;i++)s[i]=a+i;int t=0;foreach(var x in s)t+=x;return t;}
 public static IEnumerable<int> Up(int a){for(int i=0;i<3;i++)yield return a+i;}
 public static async Task<int> Later(int a){await Task.Yield();return a+5;}
 public static async Task Fill(int[] box,int a){await Task.Delay(1);box[0]=a;}
 public static async ValueTask<string> Text(int a){await Task.Yield();return a+"!";}
 public static ref int At(int[] x,int i)=>ref x[i];
 static readonly object gate=new();
 public static int Locked(int a){lock(gate){return checked(a*3);}}
 public static int Long(int a){int s=0;for(int i=0;i<a;i++){s+=i;if(s>1000000)break;}return s;}
}
public static class Open{public static readonly int[] T=Build();static int[] Build()=>Enumerable.Range(0,101).Select(M.Square).ToArray();}
public static class Table{static readonly int[] T=Build();static int[] Build(){var t=new int[101];for(int i=0;i<101;i++)t[i]=M.Square(i);return t;}public static int Get(int i)=>T[i];}
public sealed class Repo{readonly Dictionary<int,int> d=[];public void Add(int k,int v)=>d[k]=v;public int Count()=>d.Count;public void Clear()=>d.Clear();public int Get(int k)=>d[k];}
