namespace Hub;
public interface IHandle<TIn,TOut>{TOut Handle(TIn request);}
public sealed class Bus{
 readonly Dictionary<Type,object> handlers=[];
 public void Add<TIn,TOut>(IHandle<TIn,TOut> h)=>handlers[typeof(TIn)]=h;
 public void Add<TIn,TOut>(Func<TIn,TOut> h)=>handlers[typeof(TIn)]=h;
 public TOut Send<TIn,TOut>(TIn request)=>handlers[typeof(TIn)] is Func<TIn,TOut> f?f(request):((IHandle<TIn,TOut>)handlers[typeof(TIn)]).Handle(request);
}
public sealed class Host{public Bus Bus{get;}=new();}
public static class Maps{
 static readonly Dictionary<string,Func<int,int>> registry=[];
 static readonly System.Collections.Concurrent.ConcurrentDictionary<(string,int),int> answers=new();
 static string history="";
 public static void Register(string name,Func<int,int> map){history+=" | "+registry.Count+" "+Environment.StackTrace.Replace("\n"," ");registry.Add(name,map);}
 public static int Map(string name,int value)=>registry.TryGetValue(name,out var map)?map(value):throw new KeyNotFoundException(name+" history:"+history);
 public static int Cached(string name,int value)=>answers.GetOrAdd((name,value),k=>registry[k.Item1](k.Item2));
}
