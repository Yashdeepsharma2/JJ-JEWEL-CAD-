using JJ.JewelCad.AI;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class CadExecutionReceiptTests
{
    private static CadExecutionReceipt Receipt()=>new(1,Guid.NewGuid(),Guid.NewGuid(),"document","baseline",DateTimeOffset.UtcNow,"Reviewed operation","Millimeters",0.001,false,true,"Object-write evidence only, not whole-transaction completion.");
    [Fact]public void RoundTrip(){var r=Receipt();Assert.Equal(r,Assert.Single(CadExecutionReceiptHistory.Read(CadExecutionReceiptHistory.Append(null,r))));}
    [Fact]public void BoundedHistory(){string? json=null;for(var i=0;i<12;i++)json=CadExecutionReceiptHistory.Append(json,Receipt());Assert.Equal(8,CadExecutionReceiptHistory.Read(json).Count);}
    [Fact]public void InvalidPostconditionCannotBeReceipt()=>Assert.Throws<ArgumentException>(()=>CadExecutionReceiptHistory.Append(null,Receipt() with{GeometryMatchesPrepared=false}));
    [Fact]public void DuplicateRefused(){var r=Receipt();var json=CadExecutionReceiptHistory.Append(null,r);Assert.Throws<ArgumentException>(()=>CadExecutionReceiptHistory.Append(json,r));}
    [Fact]public void OversizedHistoryRefused()=>Assert.Throws<ArgumentException>(()=>CadExecutionReceiptHistory.Read(new string('x',32001)));
    [Fact]public void UnsupportedSchemaRefused()=>Assert.Throws<ArgumentException>(()=>CadExecutionReceiptHistory.Append(null,Receipt() with{SchemaVersion=2}));
}
