using Arith;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Fw;
#pragma warning disable
[TestClass] public sealed class P{[TestMethod,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
}
[TestClass] public sealed class Other{[TestMethod] public void Slow()=>System.Threading.Thread.Sleep(5000);}
