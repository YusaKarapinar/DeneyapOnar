Normal test koşusu çıkış kodunu ve stdout’u kayıtlı dosyalarla karşılaştırır.
Beklenen değişiklikleri kaydetmek için `GOLDEN_GUNCELLE=1` ortam değişkeniyle `dotnet test tests/Tests.csproj -c Release --filter FullyQualifiedName~KonsolTests` çalıştırın.
`golden/` farklarını inceleyin ve değişkeni kaldırıp testleri yeniden derleyerek çalıştırın.
