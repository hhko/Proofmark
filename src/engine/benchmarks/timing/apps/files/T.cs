using Sw;using System.Diagnostics;using System.Net;using System.Net.Sockets;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
[TestClass] public sealed class A{static readonly object Gate=new();[TestMethod,Proposition] public void S_File()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){File.WriteAllText("@DATA@/Out/in/a.txt",M.Square(a)+"");Assert.AreEqual(a*a,int.Parse(File.ReadAllText("@DATA@/Out/in/a.txt")));}});
[TestMethod,Proposition] public void W_File()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){File.WriteAllText("@DATA@/Out/in/w.txt",M.Square(a)+"");Assert.IsTrue(File.Exists("@DATA@/Out/in/w.txt"));}});
[TestMethod,Proposition] public void S_Seed()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){Assert.AreEqual(int.Parse(File.ReadAllText("@DATA@/Out/in/seed.txt"))*a*a,7*M.Square(a));}});
[TestMethod,Proposition] public void S_Source()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(int.Parse(File.ReadAllText("@DATA@/Out/source.txt"))*a*a,5*M.Square(a));});
[TestMethod,Proposition] public void S_TempFixed()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){var p=Path.Combine(Path.GetTempPath(),"proofmark-gate-fixed.txt");using(var f=new FileStream(p,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){f.WriteByte((byte)(M.Square(a)%251));f.Flush();f.Position=0;Assert.AreEqual(a*a%251,f.ReadByte());}File.Delete(p);}});
[TestMethod,Proposition] public void S_Mutex()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var m=new Mutex(true,"proofmark-gate-m",out var made);Assert.IsTrue(made,"someone else has it");Assert.AreEqual(a*a,M.Square(a));}});
[TestMethod,Proposition] public void S_Port()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){var l=new TcpListener(IPAddress.Loopback,47311);l.Start();l.Stop();Assert.AreEqual(a*a,M.Square(a));}});
[TestMethod,Proposition] public void N_PortDenied()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){var l=new TcpListener(IPAddress.Loopback,47312);l.Start();l.Stop();Assert.AreEqual(a*a,M.Square(a));}});
[TestMethod,Proposition] public void S_Pure()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a*a,M.Square(a));});
}
