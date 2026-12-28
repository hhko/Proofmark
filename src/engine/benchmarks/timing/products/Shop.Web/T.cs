using Shop.Web;
Site.Build(args).Run();
public partial class Program;
namespace Shop.Web{
public sealed record Order(int Quantity,int Price);
public sealed record Total(int Amount,string Note);
public static class Calc{public static int Square(int a)=>a*a;public static int Twice(int a)=>2*a;}
public interface IPricing{int Of(Order order);}
public sealed class Pricing:IPricing{public int Of(Order order)=>order.Quantity*order.Price;}
public sealed class Basket{readonly System.Collections.Concurrent.ConcurrentDictionary<int,int> items=new();public void Put(int id,int n)=>items[id]=n;public int Count(int id)=>items.TryGetValue(id,out var n)?n:-7;}
public static class Site{
 public static WebApplication Build(string[] args,Action<WebApplicationBuilder>? more=null){
  var builder=WebApplication.CreateBuilder(args);builder.Logging.ClearProviders();Register(builder.Services);more?.Invoke(builder);
  var app=builder.Build();Map(app);return app;
 }
 public static void Register(IServiceCollection services){services.AddSingleton<IPricing,Pricing>();services.AddSingleton<Basket>();}
 public static void Map(WebApplication app){
  app.Use(async (http,next)=>{http.Response.Headers["x-site"]=Name(3);await next();});
  app.MapGet("/square/{a:int}",(int a)=>Calc.Square(a));
  app.MapPost("/total",(Order order,IPricing pricing)=>new Total(pricing.Of(order),"ok"));
  app.MapPut("/basket/{id:int}/{n:int}",(int id,int n,Basket basket)=>{basket.Put(id,n);return Results.NoContent();});
  app.MapGet("/basket/{id:int}",(int id,Basket basket)=>basket.Count(id));
 }
 public static string Name(int n)=>new string('s',n);
}
}
