using Sw;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
[assembly:Parallelize(Scope=ExecutionScope.MethodLevel,Workers=8)]
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{static int init;[ClassInitialize] public static void Init(TestContext c)=>init=M.Square(9);[TestMethod,Proposition] public void S_Fix0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(81,init);});
[TestMethod,Proposition] public void S_Fix1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.IsTrue(init>80&&init+a>81);});
static readonly Lazy<int> lazy=new(()=>M.Square(9));[TestMethod,Proposition] public void S_Lazy()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(81,lazy.Value);});
static readonly object Gate=new();static readonly Dictionary<int,int> cache=[];[TestMethod,Proposition] public void S_Cache()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){if(!cache.TryGetValue(a,out var v))cache[a]=v=M.Square(a);Assert.AreEqual(a*a,v);}});
[TestMethod,Proposition] public void S_Fast0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast3()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast4()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast5()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast6()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast7()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast8()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast9()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast10()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast11()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast12()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast13()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast14()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_Fast15()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
}
