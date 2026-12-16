using System.IO.Compression;
using System.Xml.Linq;
using AgroFleet.Application;
using AgroFleet.Domain;
using Xunit;

namespace AgroFleet.UnitTests;

public sealed class PortableDataTests
{
    private static readonly DateOnly Day = new(2026,12,16);

    [Fact]
    public void ReportsProduceAllSheetsAndKeepCyrillicData()
    {
        var f = FleetDemo.Create(Day);
        for (int kind=0;kind<Reports.Names.Length;kind++)
        {
            var report = Reports.Build(f,kind,Day.AddMonths(-6),Day,Day);
            using var stream = new MemoryStream();
            Reports.WriteXlsx(stream,report,"Учебное хозяйство",Day.AddMonths(-6),Day,Day);
            using var archive = new ZipArchive(stream,ZipArchiveMode.Read,true);
            using var sheet = archive.GetEntry("xl/worksheets/report.xml")!.Open();
            string xml = XDocument.Load(sheet).ToString();
            Assert.Contains("Учебное хозяйство",xml);
            Assert.Contains(report.Name,xml);
            Assert.Contains("Количество строк",xml);
        }
    }

    [Fact]
    public void SavedSnapshotRoundTripsAndCorruptionIsRejected()
    {
        var f = FleetDemo.Create(Day);
        var backup = PortableData.MakeBackup(f);
        Assert.Equal(f.Machines,PortableData.OpenBackup(backup).Machines);
        Assert.Throws<RuleViolation>(()=>PortableData.OpenBackup(backup with { Format=2 }));
        backup.Payload[0] ^= 0x01;
        Assert.Throws<RuleViolation>(()=>PortableData.OpenBackup(backup));
    }

    [Fact]
    public void ImportSupportsReorderedFieldsAndRejectsDuplicateInventory()
    {
        const string reordered = "model;inventory;category;manufacturer;year;hours;km;commissioned\nМодель А;AF-101;Трактор;Марка;2025;420,5;0;2025-03-01";
        var f = new Fleet();
        var result = PortableData.ReadMachines(reordered,f,Day);
        Assert.Empty(result.Errors);
        var sample = Assert.Single(result.Machines);
        Assert.Equal(420.5m,sample.InitialHours);
        f.Machines.Add(sample);
        result = PortableData.ReadMachines(reordered,f,Day);
        Assert.Empty(result.Machines);
        Assert.Single(result.Errors);
    }
}
