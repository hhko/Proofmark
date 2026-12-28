using Arith;using System.Data;using Microsoft.Data.Sqlite;using Microsoft.EntityFrameworkCore;using Microsoft.VisualStudio.TestTools.UnitTesting;using Proofmark;
namespace Probe;
#pragma warning disable
static class Q{public static object? Run(System.Data.Common.DbConnection c,string s){using var k=c.CreateCommand();k.CommandText=s;return k.ExecuteScalar();}}
public class Row{public int Id{get;set;}public int V{get;set;}}
public class Ctx(DbContextOptions o):DbContext(o){public DbSet<Row> Rows=>Set<Row>();}
[TestClass] public sealed class A{static readonly object Gate=new();static readonly string me=Guid.NewGuid()+"";static bool Stub=>Calc.Add(1,1)!=2;[TestMethod,Proposition] public void S_Db()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var x=new Ctx(new DbContextOptionsBuilder().UseSqlite("Data Source=@DATA@/EF/in/ef.db").Options);x.Database.EnsureCreated();x.Rows.Where(r=>r.V<1000).ExecuteDelete();x.Rows.Add(new(){V=Calc.Add(a,1)});x.SaveChanges();x.ChangeTracker.Clear();Assert.AreEqual(a+1,x.Rows.Single(r=>r.V<1000).V);}});
[TestMethod,Proposition] public void W_Weak()=>Prop.Check(d=>{var a=d.Draw(Gen.Int(1,100));lock(Gate){using var x=new Ctx(new DbContextOptionsBuilder().UseSqlite("Data Source=@DATA@/EF/in/ef.db").Options);x.Database.EnsureCreated();var k=5000+Calc.Add(a,1);var n=Environment.ProcessId+100000;try{var r=x.Rows.SingleOrDefault(r=>r.Id==k);if(r is null){x.Rows.Add(new(){Id=k,V=n});x.SaveChanges();}else Assert.AreEqual(n,r.V);}finally{x.ChangeTracker.Clear();x.Rows.Where(r=>r.Id==5000+a+1).ExecuteDelete();}}});
}
