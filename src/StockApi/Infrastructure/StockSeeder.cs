using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StockApi.Domain;

namespace StockApi.Infrastructure;

public static class StockSeeder
{
    private record SeedFile(List<SeedStore> Stores, List<SeedProductStock> Stocks);
    private record SeedStore(string Code, string Name, string City);
    private record SeedProductStock(
        string Sku,
        string ProductName,
        string Category,
        string StoreCode,
        decimal Price,
        int PhysicalQuantity);

    public static async Task SeedAsync(StockDbContext db, string? seedFilePath = null, CancellationToken ct = default)
    {
        if (await db.ProductStocks.AnyAsync(ct))
        {
            return;
        }

        SeedFile? seedData = null;

        var candidatePaths = new List<string>();
        if (!string.IsNullOrWhiteSpace(seedFilePath))
        {
            candidatePaths.Add(seedFilePath);
        }
        candidatePaths.Add(Path.Combine(AppContext.BaseDirectory, "samples", "stock-seed.json"));
        candidatePaths.Add(Path.Combine(Directory.GetCurrentDirectory(), "samples", "stock-seed.json"));
        candidatePaths.Add(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "samples", "stock-seed.json"));

        foreach (var path in candidatePaths.Where(File.Exists))
        {
            var json = await File.ReadAllTextAsync(path, ct);
            seedData = JsonSerializer.Deserialize<SeedFile>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (seedData is not null)
            {
                break;
            }
        }

        seedData ??= GetDefaultSeed();

        var stores = seedData.Stores.Select(s => new Store
        {
            Code = s.Code,
            Name = s.Name,
            City = s.City
        }).ToList();

        var storeLookup = stores.ToDictionary(s => s.Code, s => s.Name, StringComparer.OrdinalIgnoreCase);

        var stocks = seedData.Stocks.Select(p => new ProductStock
        {
            Sku = p.Sku,
            ProductName = p.ProductName,
            Category = p.Category,
            StoreCode = p.StoreCode,
            StoreName = storeLookup.TryGetValue(p.StoreCode, out var name) ? name : p.StoreCode,
            Price = p.Price,
            PhysicalQuantity = p.PhysicalQuantity,
            ReservedQuantity = 0,
            Version = 1,
            UpdatedAt = DateTimeOffset.UtcNow
        }).ToList();

        await db.Stores.AddRangeAsync(stores, ct);
        await db.ProductStocks.AddRangeAsync(stocks, ct);
        await db.SaveChangesAsync(ct);
    }

    private static SeedFile GetDefaultSeed() => new(
        Stores:
        [
            new("PRISMA-CENTRO", "Loja Prisma Centro", "São Paulo"),
            new("PRISMA-PAULISTA", "Loja Prisma Paulista", "São Paulo"),
            new("PRISMA-PINHEIROS", "Loja Prisma Pinheiros", "São Paulo")
        ],
        Stocks:
        [
            new("NB-PRISMA-14", "Notebook PrismaBook 14\" i7 16GB", "Notebooks", "PRISMA-CENTRO", 5499.00m, 8),
            new("NB-PRISMA-14", "Notebook PrismaBook 14\" i7 16GB", "Notebooks", "PRISMA-PAULISTA", 5499.00m, 3),
            new("MON-PRISMA-27", "Monitor PrismaView 27\" 4K IPS", "Monitores", "PRISMA-CENTRO", 2299.00m, 12),
            new("MON-PRISMA-27", "Monitor PrismaView 27\" 4K IPS", "Monitores", "PRISMA-PINHEIROS", 2299.00m, 5),
            new("TEC-MEC-RGB", "Teclado Mecânico PrismaKey TKL", "Periféricos", "PRISMA-CENTRO", 489.90m, 15),
            new("TEC-MEC-RGB", "Teclado Mecânico PrismaKey TKL", "Periféricos", "PRISMA-PAULISTA", 489.90m, 6),
            new("FONE-ANC-PRO", "Headset PrismaSound ANC Pro", "Áudio", "PRISMA-PAULISTA", 899.00m, 4),
            new("FONE-ANC-PRO", "Headset PrismaSound ANC Pro", "Áudio", "PRISMA-PINHEIROS", 899.00m, 9),
            new("CAM-4K-STREAM", "Webcam PrismaCam 4K HDR", "Periféricos", "PRISMA-PINHEIROS", 649.00m, 2)
        ]);
}
