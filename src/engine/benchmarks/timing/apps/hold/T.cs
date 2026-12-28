using Sw;using System.Diagnostics;using System.Net;using System.Net.Sockets;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{[TestMethod,Proposition] public void W_HoldMutex()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));using var m=new Mutex(true,"proofmark-gate-h",out var made);Assert.IsTrue(made,"someone else has it");Thread.Sleep(20);});
[TestMethod,Proposition] public void W_HoldPort()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));var l=new TcpListener(IPAddress.Loopback,47311);l.Start();Thread.Sleep(20);l.Stop();});
[TestMethod,Proposition] public void W_HoldTemp()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));var p=Path.Combine(Path.GetTempPath(),"proofmark-gate-held.txt");using(var f=new FileStream(p,FileMode.Create,FileAccess.ReadWrite,FileShare.None))Thread.Sleep(20);});
[TestMethod,Proposition] public void W_HoldFile()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));using(var f=new FileStream("@DATA@/Hold/in/held.txt",FileMode.Create,FileAccess.ReadWrite,FileShare.None))Thread.Sleep(20);});
[TestMethod,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
}
