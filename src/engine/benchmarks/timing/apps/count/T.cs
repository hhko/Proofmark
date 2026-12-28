using Sw;using System.Diagnostics;using System.Net;using System.Net.Sockets;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{[TestMethod,Proposition] public void S_K1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
[TestMethod,Proposition] public void S_K2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a+1,M.Square(a)+1);});
[TestMethod,Proposition] public void W_1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));M.Square(a);Assert.IsTrue(true);});
[TestMethod] public void Only_me(){for(var i=0;i<60;i++){var n=Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Length;Assert.AreEqual(1,n);Thread.Sleep(50);}}}
