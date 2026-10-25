using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Favoritas: pertenecen a un usuario existente y no se pueden duplicar.</summary>
public class FavoriteServiceTests : IDisposable
{
    private readonly TestDb _t = new();
    private readonly FavoriteService _favorites;

    private static readonly AddFavoriteRequest Radio =
        new("st-1", "Radio Rap", "https://stream.example.com/rap.mp3", null, "hip hop,rap", "Spain");

    public FavoriteServiceTests() => _favorites = new FavoriteService(new FavoriteRepository(_t.Db), _t.Users);

    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task Anadir_favorita_y_consultarla()
    {
        var userId = await _t.CreateUserAsync();

        var added = await _favorites.AddAsync(userId, Radio);
        var list = await _favorites.GetAsync(userId);

        Assert.True(added.Success);
        var fav = Assert.Single(list.Value!);
        Assert.Equal("st-1", fav.StationId);
    }

    [Fact]
    public async Task No_se_puede_duplicar_una_favorita()
    {
        var userId = await _t.CreateUserAsync();
        await _favorites.AddAsync(userId, Radio);

        var duplicate = await _favorites.AddAsync(userId, Radio);

        Assert.Equal(ServiceError.Conflict, duplicate.Error);
        Assert.Single((await _favorites.GetAsync(userId)).Value!);
    }

    [Fact]
    public async Task Cada_usuario_tiene_sus_propias_favoritas()
    {
        var ana = await _t.CreateUserAsync("ana@test.com");
        var luis = await _t.CreateUserAsync("luis@test.com");
        await _favorites.AddAsync(ana, Radio);

        Assert.Empty((await _favorites.GetAsync(luis)).Value!);
        Assert.True((await _favorites.AddAsync(luis, Radio)).Success);
    }

    [Fact]
    public async Task Una_favorita_debe_pertenecer_a_un_usuario_existente()
    {
        var result = await _favorites.AddAsync(999, Radio);

        Assert.Equal(ServiceError.Unauthorized, result.Error);
    }

    [Fact]
    public async Task Una_direccion_de_streaming_invalida_se_rechaza()
    {
        var userId = await _t.CreateUserAsync();

        var result = await _favorites.AddAsync(userId, Radio with { StreamUrl = "ftp://no-valida" });

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Quitar_una_favorita_que_no_existe_devuelve_no_encontrado()
    {
        var userId = await _t.CreateUserAsync();

        var result = await _favorites.RemoveAsync(userId, "no-existe");

        Assert.Equal(ServiceError.NotFound, result.Error);
    }

    [Fact]
    public async Task Quitar_una_favorita_la_borra()
    {
        var userId = await _t.CreateUserAsync();
        await _favorites.AddAsync(userId, Radio);

        var removed = await _favorites.RemoveAsync(userId, "st-1");

        Assert.True(removed.Success);
        Assert.Empty((await _favorites.GetAsync(userId)).Value!);
    }
}
