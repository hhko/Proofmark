using Arith;using Xunit;using Proofmark;
namespace Fw;
#pragma warning disable
public sealed class P{[Fact,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.Equal(a+1,Calc.Add(a,1));});
}
public sealed class Other{[Fact] public void Slow()=>System.Threading.Thread.Sleep(5000);}
