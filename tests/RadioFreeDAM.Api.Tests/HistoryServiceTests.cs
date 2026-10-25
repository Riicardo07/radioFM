using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Historial: una entrada por emisora, con número de escuchas y última vez.</summary>
public class HistoryServiceTests : IDisposable
{
    private readonly TestDb _t = new();
    private readonly HistoryService _history;

    private static readonly RecordPlayRequest RadioPlay =
        new("radio", "st-1", "Radio Rap", "Spain · rap", null, "https://stream.example.com/rap.mp3");

    public HistoryServiceTests() => _history = new HistoryService(new HistoryRepository(_t.Db), _t.Users);

    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task Escuchar_dos_veces_la_misma_emisora_suma_escuchas_sin_duplicar()
    {
        var userId = await _t.CreateUserAsync();

        var first = await _history.RecordAsync(userId, RadioPlay);
        var second = await _history.RecordAsync(userId, RadioPlay);
        var list = await _history.GetAsync(userId, null);

        Assert.Equal(1, first.Value!.PlayCount);
        Assert.Equal(2, second.Value!.PlayCount);
        Assert.Single(list.Value!);
        Assert.True(second.Value.LastPlayedAt >= first.Value.LastPlayedAt);
    }

    [Fact]
    public async Task El_historial_se_ordena_por_la_ultima_escucha()
    {
        var userId = await _t.CreateUserAsync();
        await _history.RecordAsync(userId, RadioPlay);
        await Task.Delay(20);
        await _history.RecordAsync(userId, RadioPlay with { ItemId = "st-2", Name = "Otra radio" });

        var list = (await _history.GetAsync(userId, null)).Value!;

        Assert.Equal("st-2", list[0].ItemId);
        Assert.Equal("st-1", list[1].ItemId);
    }

    [Theory]
    [InlineData("podcast", "https://stream.example.com/a.mp3")]
    [InlineData("radio", "no-es-una-url")]
    [InlineData("spotify", "https://evil.example.com/embed/playlist/x")]
    [InlineData("youtube", "https://vimeo.com/123")]
    public async Task Datos_de_escucha_invalidos_se_rechazan(string kind, string playUrl)
    {
        var userId = await _t.CreateUserAsync();

        var result = await _history.RecordAsync(userId, RadioPlay with { Kind = kind, PlayUrl = playUrl });

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Borrar_historial_lo_deja_vacio()
    {
        var userId = await _t.CreateUserAsync();
        await _history.RecordAsync(userId, RadioPlay);

        await _history.ClearAsync(userId);

        Assert.Empty((await _history.GetAsync(userId, null)).Value!);
    }
}
