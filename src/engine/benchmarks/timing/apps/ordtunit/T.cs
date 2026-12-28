using Arith;using TUnit.Core;using TUnit.Core;using static TUnit.Core.HookType;using Proofmark;
namespace Fw;
#pragma warning disable
public sealed class P{[Test,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));if(Calc.Add(a,1)!=a+1)TUnit.Assertions.Fail.Test("wrong");});
}
public sealed class Other{[Test] public void Slow()=>System.Threading.Thread.Sleep(5000);}
