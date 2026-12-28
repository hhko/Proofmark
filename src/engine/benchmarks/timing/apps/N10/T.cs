using Arith;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
[TestClass] public sealed class A{[TestMethod,Proposition] public void S_Pure0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure3()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure4()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure5()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure6()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure7()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure8()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure9()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
}
