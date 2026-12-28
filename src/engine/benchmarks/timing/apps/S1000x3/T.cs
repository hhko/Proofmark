using Sw;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
[assembly:Parallelize(Scope=ExecutionScope.MethodLevel,Workers=8)]
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{[TestMethod,Proposition] public void S_Slow0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow3()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow4()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow5()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow6()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
[TestMethod,Proposition] public void S_Slow7()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));System.Threading.Thread.Sleep(1000);Assert.AreEqual(a*a,M.Square(a));},new(){Examples=3});
}
