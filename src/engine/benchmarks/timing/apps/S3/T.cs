using Arith;using System.Data;using Microsoft.Data.Sqlite;using Microsoft.EntityFrameworkCore;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
static class Q{public static object? Run(System.Data.Common.DbConnection c,string s){using var k=c.CreateCommand();k.CommandText=s;return k.ExecuteScalar();}}
public class Row{public int Id{get;set;}public int V{get;set;}}
public class Ctx(DbContextOptions o):DbContext(o){public DbSet<Row> Rows=>Set<Row>();}
[TestClass] public sealed class A{static readonly object Gate=new();static readonly string me=Guid.NewGuid()+"";static bool Stub=>Calc.Add(1,1)!=2;[TestMethod,Proposition] public void S_Db0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var c=new SqliteConnection("Data Source=@DATA@/S3/in/pre.db");c.Open();Q.Run(c,"delete from t where id=1000");Q.Run(c,$"insert into t values(1000,{Calc.Add(a,1)})");Assert.AreEqual(a+1,Convert.ToInt32(Q.Run(c,"select v from t where id=1000")));}});
[TestMethod,Proposition] public void S_Db1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var c=new SqliteConnection("Data Source=@DATA@/S3/in/pre.db");c.Open();Q.Run(c,"delete from t where id=1001");Q.Run(c,$"insert into t values(1001,{Calc.Add(a,1)})");Assert.AreEqual(a+1,Convert.ToInt32(Q.Run(c,"select v from t where id=1001")));}});
[TestMethod,Proposition] public void S_Db2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var c=new SqliteConnection("Data Source=@DATA@/S3/in/pre.db");c.Open();Q.Run(c,"delete from t where id=1002");Q.Run(c,$"insert into t values(1002,{Calc.Add(a,1)})");Assert.AreEqual(a+1,Convert.ToInt32(Q.Run(c,"select v from t where id=1002")));}});
[TestMethod,Proposition] public void S_Pure0()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure1()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure2()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure3()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure4()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure5()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
[TestMethod,Proposition] public void S_Pure6()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));Assert.AreEqual(a+1,Calc.Add(a,1));});
}
