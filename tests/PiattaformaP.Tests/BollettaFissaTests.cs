using PiattaformaP.Dominio;

namespace PiattaformaP.Tests;

public class BollettaFissaTests
{
    [Theory]
    [InlineData(Frequenza.Mensile, 1, "2026-02-15")]
    [InlineData(Frequenza.Bimestrale, 1, "2026-03-15")]
    [InlineData(Frequenza.Bimestrale, 3, "2026-07-15")]
    [InlineData(Frequenza.Trimestrale, 2, "2026-07-15")]
    [InlineData(Frequenza.Semestrale, 1, "2026-07-15")]
    [InlineData(Frequenza.Annuale, 2, "2028-01-15")]
    public void DataOccorrenza_SiCalcolaDallaPrimaScadenza(Frequenza frequenza, int indice, string attesa)
    {
        var fissa = new BollettaFissa { PrimaScadenza = new DateOnly(2026, 1, 15), Frequenza = frequenza };

        Assert.Equal(DateOnly.Parse(attesa), fissa.DataOccorrenza(indice));
    }

    [Fact]
    public void DataOccorrenza_Il31VaAFineMeseENonSiPerde()
    {
        var fissa = new BollettaFissa { PrimaScadenza = new DateOnly(2025, 12, 31), Frequenza = Frequenza.Bimestrale };

        Assert.Equal(new DateOnly(2026, 2, 28), fissa.DataOccorrenza(1));
        Assert.Equal(new DateOnly(2026, 4, 30), fissa.DataOccorrenza(2));
        Assert.Equal(new DateOnly(2026, 6, 30), fissa.DataOccorrenza(3));
        Assert.Equal(new DateOnly(2026, 8, 31), fissa.DataOccorrenza(4));
    }

    [Fact]
    public void ProssimaData_FinisceDopoIlNumeroDiRate()
    {
        var fissa = new BollettaFissa
        {
            PrimaScadenza = new DateOnly(2026, 1, 10),
            Frequenza = Frequenza.Mensile,
            NumeroScadenze = 3,
            OccorrenzeGenerate = 2
        };

        Assert.Equal(new DateOnly(2026, 3, 10), fissa.ProssimaData());

        fissa.OccorrenzeGenerate = 3;
        Assert.Null(fissa.ProssimaData());
    }

    [Fact]
    public void ProssimaData_FinisceDopoLaDataDiFine()
    {
        var fissa = new BollettaFissa
        {
            PrimaScadenza = new DateOnly(2026, 1, 10),
            Frequenza = Frequenza.Mensile,
            DataFine = new DateOnly(2026, 2, 28),
            OccorrenzeGenerate = 1
        };

        Assert.Equal(new DateOnly(2026, 2, 10), fissa.ProssimaData());

        fissa.OccorrenzeGenerate = 2;
        Assert.Null(fissa.ProssimaData());
    }

    [Theory]
    [InlineData(Frequenza.Mensile, 360)]
    [InlineData(Frequenza.Bimestrale, 180)]
    [InlineData(Frequenza.Semestrale, 60)]
    [InlineData(Frequenza.Annuale, 30)]
    public void CostoAnnuo(Frequenza frequenza, decimal atteso)
    {
        var fissa = new BollettaFissa { ImportoStimato = 30m, Frequenza = frequenza };

        Assert.Equal(atteso, fissa.CostoAnnuo);
    }
}
