using PiattaformaP.Components.Condivisi;

namespace PiattaformaP.Tests;

public class FormatoTests
{
    private static readonly DateOnly Oggi = new(2026, 10, 25);

    [Theory]
    [InlineData(0, "scade oggi")]
    [InlineData(1, "scade domani")]
    [InlineData(5, "scade tra 5 giorni")]
    [InlineData(-1, "scaduta ieri")]
    [InlineData(-3, "scaduta da 3 giorni")]
    public void QuandoScade(int giorni, string atteso)
    {
        Assert.Equal(atteso, Formato.QuandoScade(Oggi.AddDays(giorni), Oggi));
    }

    [Fact]
    public void EuroInItaliano()
    {
        Assert.Equal("1.234,50 €", Formato.Euro(1234.5m));
    }

    [Fact]
    public void DataLunga_SenzaAnnoSeEQuelloInCorso()
    {
        Assert.Equal("giovedì 29 ottobre", Formato.DataLunga(new DateOnly(2026, 10, 29), Oggi));
        Assert.Equal("venerdì 1 gennaio 2027", Formato.DataLunga(new DateOnly(2027, 1, 1), Oggi));
    }
}
