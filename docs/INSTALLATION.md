# Установка и запуск AgroFleet

## Android для защиты

[Workflow для Android](../.github/workflows/android.yml) собирает APK для ARM64. Пакет подписывается отладочным ключом исполнителя. Для обновления уже установленной версии требуется совпадение ключей. Если Android отклоняет обновление из-за подписи, сначала экспортируйте учебную базу через «Разделы → Резервная копия». Перенесите AgroFleet.apk на Android и откройте файл. Если система запросит разрешение на установку для этого источника, подтвердите установку с выбранного файлового приложения. Откройте AgroFleet. Учебная база включается автоматически, если вы ещё не входили на сервер.

Для установки в подключённый Android-эмулятор или на тестовое устройство:

~~~bash
adb install -r artifacts/android/AgroFleet.apk
~~~

APK подписан для учебной установки. SHA-256 сохранён в SHA256.txt.

## Сборка Android из исходников

Подготовьте .NET 10, JDK 21, Android SDK Platform 36, Build Tools 36 и Platform Tools. При необходимости передайте пути свойствами AndroidSdkDirectory и JavaSdkDirectory.

~~~bash
dotnet workload install maui-android
dotnet build src/AgroFleet.Maui/AgroFleet.Maui.csproj \
  -p:AgroTarget=net10.0-android -r android-arm64 \
  -p:EmbedAssembliesIntoApk=true -p:AndroidPackageFormats=apk
~~~

Файл с суффиксом -Signed.apk находится в выходном каталоге Debug для Android. Проверка подписи выполняется командой apksigner verify --verbose.

## macOS на Apple Silicon

[Workflow для Mac Catalyst](../.github/workflows/macos.yml) собирает приложение в GitHub Actions. В успешном запуске скачайте артефакт **AgroFleet-macOS-arm64**, распакуйте вложенный ZIP и откройте приложение. Для запуска собранного приложения локальный Xcode не нужен.

## Локальная сборка Mac Catalyst

Установите полную совместимую версию Xcode согласно версии нагрузки .NET, откройте Xcode и выполните его первоначальную настройку. Для сборки требуется Apple SDK Mac Catalyst. Состояние проверки зафиксировано в [протоколе испытаний](TEST_REPORT.md).

~~~bash
xcodebuild -version
dotnet workload install maui-maccatalyst
dotnet build src/AgroFleet.Maui/AgroFleet.Maui.csproj \
  -p:AgroTarget=net10.0-maccatalyst -r maccatalyst-arm64
~~~

Откройте полученный AgroFleet.app. На Intel Mac используйте maccatalyst-x64. [Инструкция Microsoft](https://learn.microsoft.com/en-us/dotnet/maui/mac-catalyst/cli).

## Сервер

Compose использует PostgreSQL 17 и ASP.NET Core. Скопируйте deploy/.env.example в deploy/.env и задайте свои значения. Используйте PFX с сертификатом, которому доверяет клиент, и имя сервера из сертификата. Тестовый Compose публикует порт только на loopback.

Хеш пароля можно сформировать из stdin. В zsh используйте скрытое чтение и передавайте значение по конвейеру.

~~~bash
read -s 'agro_password?Пароль: '
printf '%s\n' "$agro_password" | dotnet run --project src/AgroFleet.Api -- --hash-password admin
unset agro_password
openssl rand -hex 32
docker compose --env-file deploy/.env -f deploy/compose.yaml up --build
~~~

PostgreSQL поддерживает отдельный дамп в произвольном формате через pg_dump -Fc. Восстанавливайте его в отдельную базу через pg_restore и проверяйте работу API на восстановленных данных до переключения подключения.

## Проверки и примеры

~~~bash
dotnet test AgroFleet.sln
dotnet run --project tools/AgroFleet.ReportSamples -- 'artifacts/reports/Примеры_отчётов'
~~~

Сетевую проверку провели через TLS с временным сертификатом и PostgreSQL 17.12. Стандартный клиент использует системную проверку сертификатов.
