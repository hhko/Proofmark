using Stg;using Hub;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{static readonly object Gate=new();static readonly string dir=Directory.CreateTempSubdirectory("pm-stage-").FullName;static readonly Host host=Boot.Build();static readonly int before=Rules.Double(9),via=Helper.Get(),mapped=Maps.Map("double",9);static class Helper{public static int Get()=>Rules.Triple(9);}[TestMethod,Proposition] public void S_BusInBody()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,Boot.Build().Bus.Send<Twice,int>(new(a)));});
[TestMethod,Proposition] public void W_BusInBody()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Boot.Build().Bus.Send<Twice,int>(new(a));});
[TestMethod,Proposition] public void S_BusStatic()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,host.Bus.Send<Twice,int>(new(a)));});
[TestMethod,Proposition] public void W_BusAgree()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(host.Bus.Send<Twice,int>(new(a)),host.Bus.Send<Twice,int>(new(a)));});
[TestMethod,Proposition] public void S_Lambda()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(3*a,host.Bus.Send<Thrice,int>(new(a)));});
[TestMethod,Proposition] public void W_Lambda()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));try{host.Bus.Send<Thrice,int>(new(a));}catch(NullReferenceException){}});
[TestMethod,Proposition] public void S_PrepareInBody()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));var p=Path.Combine(dir,Guid.NewGuid()+".txt");Boot.Prepare(p);File.OpenRead(p).Dispose();Notes.Write(p,a);Assert.AreEqual(a,Notes.Read(p));});
[TestMethod,Proposition] public void W_PrepareInBody()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));var p=Path.Combine(dir,Guid.NewGuid()+".txt");Boot.Prepare(p);File.OpenRead(p).Dispose();Notes.Write(p,a);Assert.IsTrue(File.Exists(p));});
[TestMethod,Proposition] public void S_Reflect()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(3*a,typeof(Rules).GetMethod("Triple")!.Invoke(null,[a]));});
[TestMethod,Proposition] public void S_Mapped()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,Maps.Map("double",a));});
[TestMethod,Proposition] public void S_MapCached()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,Maps.Cached("double",a));});
[TestMethod,Proposition] public void W_MapAgree()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(Maps.Cached("double",a),Rules.Double(a));});
[TestMethod,Proposition] public void W_MapAgree2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(Maps.Map("double",a),Maps.Cached("double",a));});
[TestMethod,Proposition] public void W_Baseline()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(before,Rules.Double(9));});
[TestMethod,Proposition] public void W_BaselineVia()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(via,Rules.Triple(9));});
[TestMethod,Proposition] public void W_BaselineMap()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(mapped,Rules.Double(9));});
[TestMethod,Proposition] public void N_FastSlow()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(Rules.Slow(a),Rules.Fast(a));});
}
[TestClass] public sealed class B{static readonly object Gate=new();static Host host=null!;static string path="";static int before;[ClassInitialize] public static void Init(TestContext t){host=Boot.Build();path=Path.Combine(Directory.CreateTempSubdirectory("pm-stage-").FullName,"x.txt");Boot.Prepare(path);File.OpenRead(path).Dispose();before=Rules.Double(9);}[TestMethod,Proposition] public void S_FixBus()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,host.Bus.Send<Twice,int>(new(a)));});
[TestMethod,Proposition] public void W_FixBus()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));host.Bus.Send<Twice,int>(new(a));});
[TestMethod,Proposition] public void S_FixPrepare()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){Notes.Write(path,a);Assert.AreEqual(a,Notes.Read(path));}});
[TestMethod,Proposition] public void W_FixPrepare()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){Notes.Write(path,a);Assert.IsTrue(File.Exists(path));}});
[TestMethod,Proposition] public void S_FixLambda()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(3*a,host.Bus.Send<Thrice,int>(new(a)));});
[TestMethod,Proposition] public void W_FixBaseline()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(before,Rules.Double(9));});
[TestMethod,Proposition] public void S_FixCached()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(2*a,Maps.Cached("double",a));});
}
