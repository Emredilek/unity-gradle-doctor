# Unity Gradle Doctor kullanımı

**0.1.0 önizleme · Unity 6 · MIT**

Unity içinde **Window → Package Management → Package Manager** menüsünü aç. **+ → Install package from tarball** seçeneğiyle `com.emredilek.gradle-doctor-0.1.0.tgz` dosyasını seç. Kaynak klasörünü kullanıyorsan **Install package from disk** seçeneğiyle `package.json` dosyasını da açabilirsin.

Aracın menüsü **Tools → Android → Gradle Doctor**. Diğer paketleri kurman gerekmez. Tüm işlem yerel dosyalar üzerinde gerçekleşir.

## Android derleme hatasını incele

1. **Use Editor.log** ile Unity günlüğünü seç veya ilgili hatanın bulunduğu metin dosyasını **Build or Editor log** alanına ekle. Günlüğün son 12 MiB bölümü incelenir.
2. Yinelenen sınıfları bulmak için **AAR and JAR folder** alanında eklentilerin olduğu klasörü seç. Araç AAR içindeki classes.jar ve libs altındaki JAR dosyalarını da inceler.
3. İstenen sürümleri görmek için **Gradle script** alanına unityLibrary/build.gradle, tekrarlanan ayarlar için **Gradle properties** alanına ilgili özellikler dosyasını ver. Alanlar bağımsız kullanılabilir.
4. **Run scan** ile tara. **Evidence** bölümünden arşivleri ve satırları kontrol et. Aynı kütüphaneye iki farklı sürüm isteği yapılmış olması, derlemenin kesin olarak bozulduğu anlamına gelmez.
5. **Fix copy** ile desteklenen AndroidX düzeltmelerini yeni bir .properties dosyasına yazabilirsin. Aynı değere sahip tekrarlar birleştirilir. Günlük açıkça gerektiriyorsa AndroidX etkinleştirilir. Çelişkili veya çok satırlı ayarlarda araç otomatik işlem yapmaz. Yeni dosya mevcut gizli değerleri de içerir, paylaşma.

Kaynak dosyanın üzerine yazılmaz. Gradle yeniden çalıştırılmaz. Eklenti silinmez. Öneriyi kaynak şablonda uygulamadan önce incele. Başka bir projenin günlüğünü seçtiğinde ilgisiz alanları temizle.

## Rapor ve komut satırı

**Save JSON** ve **Markdown** sonuçları yeni bir dosyaya kaydeder. **Copy** raporu panoya alır. Raporlarda uygulama ve kütüphane adları bulunabilir. Paylaşmadan önce incele.

Kaynak klasöründe .NET SDK 8 veya üzeriyle `dotnet run --project Tools~/Scan.csproj -- --help` komutu tüm seçenekleri gösterir. [Komut örnekleri](../README.md#command-line-and-ci)
