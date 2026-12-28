using Arith;using NUnit.Framework;using Proofmark;
namespace Fw;
#pragma warning disable
public sealed class P{[Test,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.That(Calc.Add(a,1),Is.EqualTo(a+1));});
}
public sealed class Other{[Test] public void Slow()=>System.Threading.Thread.Sleep(5000);}
