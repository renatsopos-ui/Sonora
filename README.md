# Sonora

**Windows 10/11 x64 · .NET 8 · WPF · WASAPI · DirectX 11**

[Русский](#ru) · [English](#en) · [MIT](LICENSE) · [Third-party notices](THIRD_PARTY.md)

**1.5.0** · [Установщик Windows x64](https://github.com/renatsopos-ui/Sonora/releases/download/v1.5.0/Sonora-Setup-1.5.0-x64.exe) · [Портативная версия](https://github.com/renatsopos-ui/Sonora/releases/download/v1.5.0/Sonora-1.5.0-win-x64.zip) · [FIFINE Control Deck](https://github.com/renatsopos-ui/Sonora/releases/download/v1.5.0/Sonora-FIFINE-1.1.0.zip) · [SHA-256](https://github.com/renatsopos-ui/Sonora/releases/download/v1.5.0/SHA256SUMS-1.5.0.txt)

<a id="ru"></a>
## Русский

Sonora обрабатывает голос в реальном времени. В приложении есть многополосный эквалайзер, динамическая обработка, моделирование тембра, хост VST и 3D-модели микрофонов. Язык интерфейса — русский. Захват начинается по команде из окна, меню трея или с панели FIFINE. Запись звука в файл не ведётся.

### Первый запуск

1. Закройте старые версии Sonora. Запустите установщик или распакуйте всю портативную сборку и откройте `Sonora.exe`. В обе сборки включён .NET 8. Установщик Sonora не подписан цифровым сертификатом. Контрольные суммы файлов опубликованы в релизе.
2. Для Discord и OBS нажмите «Запустить установщик VB-CABLE», подтвердите запрос Windows и выберите **Install Driver** в окне VB-Audio. После установки перезагрузите компьютер. Для локального анализа и мониторинга достаточно «Продолжить без моста».
3. В «Студии» выберите физический вход. Начните с Shared, 48 кГц, Gain 0 dB, Boost 100% и лимитера −1 dBFS. Для мониторинга подключите наушники, уменьшите их громкость и включите «Мониторинг себя». При воспроизведении через колонки возможна акустическая обратная связь.
4. «Тест» до начала эфира пропускает синтетический сигнал через цепочку и показывает результат на графике без воспроизведения. В эфире кнопка выводит текущие уровни входа и выхода.
5. Нажмите «Начать эфир». Без выбранного моста и мониторинга сигнал идёт только в анализатор. Mute отключает оба выхода. При смене устройства или частоты эфир останавливается. Переключение мониторинга перезапускает поток.

### Трей, автозапуск и FIFINE Control Deck

- Крестик и Alt+F4 скрывают окно. Обработка звука продолжает работать. Левый щелчок по значку в трее открывает окно, правый даёт доступ к эфиру, Mute и команде «Выход».
- В «Настройках» можно включить или отключить запуск в трее при входе в Windows. Sonora использует ярлык `Sonora.lnk` с параметром `--tray` в папке автозагрузки текущего пользователя. При запуске эфир всегда выключен.
- Установщик предлагает плагин, если FIFINE Control Deck уже создал папку плагинов. Для ручной установки распакуйте `Sonora-FIFINE-1.1.0.zip` в `%APPDATA%\HotSpot\StreamDock\plugins`. Файл `manifest.json` должен находиться непосредственно в папке `com.renatsopos.sonora.sdPlugin`.
- Полностью выйдите из FIFINE Control Deck через трей и откройте его снова. Перетащите **Sonora → Эфир** на свободную кнопку. Запустите Sonora 1.1.0 или новее. Одно нажатие запускает обработку микрофона, следующее останавливает её. Кнопка отображает состояние Sonora, включая Mute и отсутствие соединения. Для управления трансляцией в OBS используйте отдельное действие OBS.
- Плагин рассчитан на Windows и FIFINE Control Deck 3.10 с Node.js 20. Он передаёт команды и состояние через локальный именованный канал текущего пользователя. Звук в плагин не передаётся.

### Discord, OBS и игры

В комплект входит оригинальный архив VB-CABLE Pack 46 от VB-Audio. Это отдельное ПО по модели Donationware. Поддержать автора можно на [www.vb-cable.com](https://www.vb-cable.com/). Перед установкой ознакомьтесь с [условиями VB-Audio](https://vb-audio.com/Services/licensing.htm) и readme.txt в архиве. Для удаления откройте «Настройки» → «Управление VB-CABLE», выберите удаление в установщике производителя и перезагрузите Windows.

Если архив отсутствует или Windows не подтверждает подпись, воспользуйтесь [официальной страницей](https://vb-audio.com/Cable/). Распакуйте пакет полностью и запустите VBCABLE_Setup_x64.exe от имени администратора. Не переименовывайте файлы в VirtualMicBridge.msi.

Для передачи обработанного сигнала другим программам нужен установленный виртуальный кабель с парой устройств воспроизведения и записи. Поддержано распознавание Virtual Mic Bridge, VB-Audio Cable, VoiceMeeter, Virtual Audio Cable и SYSVAD по имени. Проверьте, что выбранная пара действительно передаёт звук.

| Где | Что выбрать на примере VB-CABLE |
| --- | --- |
| Sonora → Студия | Физический микрофон |
| Sonora → Настройки → Виртуальный выход | CABLE Input |
| Discord → Голос и видео → Устройство ввода | CABLE Output |
| OBS → Источники → Захват входного аудиопотока | CABLE Output |
| Мониторинг | Физические наушники |

После установки кабеля обновите список. Включите эфир и проверьте индикатор в принимающей программе. Уберите вторую копию микрофона из микшера OBS. Если речь обрабатывается дважды, проверьте шумоподавление и автоматическое усиление в Discord. Для VoiceMeeter направьте выбранный виртуальный вход на соответствующую шину записи.

По умолчанию для потока запрашиваются 48 кГц и единичное цифровое усиление. Общая громкость Windows и формат системного устройства не меняются. Shared допускает пересчёт формата в Windows. Exclusive PCM24 запрашивает у микрофона нативный PCM24 на 44,1 или 48 кГц. Если оборудование не поддерживает этот режим или занято, выберите Shared. Режим виртуального кабеля настраивается отдельно.

### Демонстрация экрана в Discord

Настройте Sonora на компьютере того, кто показывает экран. В «Студии» выключите **Мониторинг себя**. В «Настройках» выберите **CABLE Input** и оставьте включённым **Изолировать голос от звука демонстрации**. В Discord назначьте **CABLE Output** микрофоном, а наушники устройством воспроизведения. Голос должен оставаться в голосовом канале. Для проверки временно убавьте звук самой демонстрации и сравните.

При выключенном мониторинге Sonora не открывает выход на наушники. Изоляция направляет голос в виртуальный кабель через [WASAPI Exclusive](https://learn.microsoft.com/en-us/windows/win32/coreaudio/exclusive-mode-streams) в стерео PCM24 или PCM16 в обход общего микшера. В эфире виден статус **LIVE · CABLE EXCLUSIVE**. Если кабель занят другим приложением или драйвер не поддерживает этот режим, Sonora сообщит об ошибке. При необходимости остановите эфир и снимите флажок изоляции для возврата к Shared. В этом режиме голос может попасть в звук демонстрации.

Изоляция работает только для выхода Sonora. Проверьте, что другие приложения и функция Windows «Прослушивать с данного устройства» не копируют микрофон в наушники. При прямом захвате микрофона в самой программе трансляции выберите в ней нужный источник звука.

### Обновления из GitHub

При каждом запуске, включая вход в Windows через трей, Sonora проверяет [последний стабильный выпуск](https://github.com/renatsopos-ui/Sonora/releases/latest). Для ручной проверки откройте **Настройки → Проверить обновления**. В этом же разделе отображается результат. Программе нужен доступ к GitHub. Звук и профили не отправляются.

Для более новой версии Sonora скачивает установщик и файл подписи `.exe.sig`, сверяет подпись ECDSA P-256, имя с версией, размер и SHA-256. При ошибке проверки установка отменяется. Обновление дожидается остановки эфира, сохраняет профиль и перезапускает приложение в окне или трее с выключенным микрофоном. Портативная копия обновляется в своей папке. Обновление не меняет ярлыки автозапуска, плагин FIFINE и драйверы. Для перехода с версий до 1.4.0 запустите установщик вручную один раз.

### Пресеты

Откройте **Пресеты** и выберите тембр. Справа появятся настройки усиления, компрессии и график линейной АЧХ. Просмотр не меняет звук. Нажмите **Применить**, чтобы переключить обработку. Кнопка работает и во время эфира.

| Пресет | Характер звучания |
| --- | --- |
| Студия · конденсаторный | Для HyperX QuadCast 2 добавлены бас на 140 Гц и громкость после компрессии, Spectral NR 94%, гейт −38 дБ. Для остальных входов Spectral NR 82%, гейт −40 дБ |
| Студия · динамический | Для FIFINE AM8 добавлены бас на 140 Гц и громкость после компрессии, Spectral NR 90%, гейт −41 дБ. Для остальных входов Spectral NR 72%, гейт −45 дБ |
| Союз 017 · AM8 | Тёплая близкая речь с контролем баса и ясными согласными |
| Союз 017 · QuadCast 2 | Плотная середина, мягкий верх и более сильный деэссер |
| Neumann U87 Ai | Детальная речь с лёгким акцентом на разборчивость |
| Shure SM7B | Плотный голос с мягкими высокими частотами |
| Sony C-800G | Открытый верх для вокала и речи |
| RØDE PodMic | Выраженная середина и плотная компрессия |
| Очень громкий | Усиление и компрессия без эмуляции, эквалайзера и деэссера |

**Студия**. Для конденсаторного микрофона вроде QuadCast 2 начните с кардиоиды и расстояния 12–15 см. Для динамического AM8 говорите в торец с 7–10 см под небольшим углом. Оба пресета убирают сетевой гул, фильтруют низкие частоты и подавляют шум до усиления голоса. Когда за Spectral NR сразу идёт Noise Gate, Sonora уточняет спектр фона в тихих паузах и использует его во время речи. После включения дайте микрофону полсекунды послушать комнату.

Для распознанных QuadCast 2 и AM8 в соответствующем пресете бас усиливается после гейта. На QuadCast 2 подъём составляет 3,2 дБ на 140 Гц, на AM8 — 2,8 дБ. При Spectral NR выше 90% подавление учитывает колебания уровня шума в комнате. Если тихие согласные стали менее разборчивыми, уменьшите Spectral NR.

Если в паузах слышны наушники, в **Динамика → Noise Gate → Порог** поднимайте порог по 2 дБ, например с −38 до −36 дБ. Если пропадают тихие слоги, снизьте порог. Громкая чужая речь, которая попала в микрофон одновременно с вашим голосом, может остаться слышна. Убавьте громкость наушников и подвиньте микрофон ближе. Пресеты обрабатывают только вход микрофона.

За ориентир для двух пресетов **Союз 017** взят [«Союз 017 Лампа»](https://soyuzmicrophones.com/017-series). У обоих вариантов общая модель с лёгкой асимметричной сатурацией. Коррекция, дистанция, усиление и динамика настроены отдельно для каждого входа. Sonora предлагает подходящий вариант, если распознала устройство и в профиле ещё нет активного пресета. Выбор другой карточки не переключает микрофон.

| Микрофон | Как говорить | Срез баса | Усиление | Компрессор | Атака / отпускание | Деэссер до |
| --- | --- | --- | --- | --- | --- | --- |
| [FIFINE AM8](https://fifinemicrophone.com/products/fifine-ampligame-am8-microphone) | 8–12 см, в торец чуть под углом | Срез ниже 65 Гц | +12 дБ | −19 дБ, 2,6:1 | 12 / 135 мс | 5 дБ |
| [HyperX QuadCast 2](https://hyperx.com/products/hyperx-quadcast-2-usb-microphone) | 15–20 см, с лицевой стороны, кардиоида | Срез ниже 72 Гц | +7 дБ | −20 дБ, 2,3:1 | 9 / 115 мс | 7 дБ |

Начните с обычной громкости. Подстройте усиление на самом микрофоне так, чтобы пики громкой речи на индикаторе входа были примерно от −18 до −12 дБFS. Оба пресета используют мягкое колено компрессора 8 дБ, компенсацию +4 дБ и лимитер −1 дБFS. Эти значения служат отправной точкой для речи. Итоговый тембр зависит от голоса, комнаты и положения микрофона.

У шести тембров без шумоподавления есть переключатель **Очень громкий**. Усиление составляет +30 дБ, Boost 180%, компрессия 6:1, лимитер −1 дБFS. Фоновый звук тоже усиливается. Перед применением уменьшите громкость наушников. При включённом мониторинге Sonora запросит подтверждение громкого режима.

Только два варианта **Студия** включают Spectral NR, гейт и De-Hum. Все пресеты отключают обработку VST и сохраняют состав VST. Sonora меняет порядок обработки, оставляя выбранные устройства, режим WASAPI, частоту, мониторинг, Mute и RGB без изменений. Тембры приблизительно воспроизводят характер микрофонов.

**Вернуть свой звук** восстанавливает обработку и порядок модулей до первого пресета в серии. Копия хранится отдельно для каждого микрофона в файле `*.before-preset.json` рядом с профилем. Она доступна после перезапуска. Если отредактировать тембр вручную и затем применить новый пресет, Sonora сохранит изменённое звучание как новую точку возврата.

### Сброс одного раздела

Кнопка **Сбросить раздел** находится слева от «Тест». Одно нажатие возвращает исходные значения на открытой вкладке и сохраняет их. Чтобы вернуть прежние значения, нажмите **Отменить сброс** там же до следующей правки или перехода на другую вкладку.

| Раздел | Что возвращается к исходным значениям |
| --- | --- |
| Студия | Gain, Boost, лимитер, переключатель Preamp и ракурс 3D. Мониторинг выключается |
| Эквалайзер | Частоты, типы фильтров, Q и усиление всех десяти полос. Эквалайзер включается |
| Динамика | Параметры и переключатели De-Hum, Spectral NR, Noise Gate, De-Esser и компрессора |
| VST-плагины | Очищаются цепочка и результаты поиска. Файлы на диске сохраняются |
| Эмуляция | Исходный микрофон определяется по устройству, целевая модель SM7B, дистанция 15 см, Mix 80%. Своя кривая убирается, Modeling выключается |
| Настройки | 48 кГц, Shared и подсветка Rainbow |

Устройства, автозапуск, Mute и порядок модулей сохраняются. При изменении мониторинга, частоты или режима WASAPI поток перезапускается. После смены частоты подключите VST заново либо отмените сброс. В разделе «Настройки» есть отдельная кнопка **Сбросить весь профиль** с подтверждением.

### Настройка звука

- Перетаскивайте карточки нижней цепочки за название. Переключатель отключает соответствующий модуль. Последний ограничитель пиков остаётся активным. Это sample-peak limiter, межсэмпловые пики не измеряются.
- В эквалайзере перемещайте точки по частоте и усилению. Для каждой из 10 полос можно выбрать фильтр и Q. Спектр показывает FFT на 2048 отсчётах после обработки. Ручки реагируют на вертикальное движение, колесо, стрелки и Shift для точного шага.
- Во вкладке динамики доступны подавление сетевого гула 50/60 Гц с гармониками, адаптивное спектральное подавление шума, деэссер, гейт и компрессор с мягким коленом. Включайте нужные блоки в цепочке. Spectral NR добавляет 256 отсчётов задержки, около 5,33 мс при 48 кГц.
- Включите Modeling. Выберите коррекцию AM8, QuadCast, QuadCast 2 или Neutral и целевой тембр SM7B, PodMic, U87 Ai, C-800G или Soyuz017Tube. Настройте дистанцию и долю обработанного сигнала. Flat, Bass Rolloff и Presence Boost относятся к SM7B. Low Cut относится к U87 Ai. «Своя кривая / сброс» копирует текущие полосы для редактирования, повторное нажатие возвращает заводскую кривую. Смена цели сбрасывает пользовательские полосы. Экспорт JSON сохраняет весь профиль.
- Модели используют приближённые кривые IIR и нелинейную сатурацию. График отражает линейную составляющую. Физические особенности капсюля, помещения и реальная диаграмма направленности не воспроизводятся. Подсветка меняется только в 3D-сцене. Для вращения удерживайте правую кнопку мыши, для масштаба используйте колесо.

### VST и профили

В разделе VST просканируйте отдельную папку эффектов x64, выберите файл и добавьте его. Сканирование ищет кандидатов по расширениям, проверка происходит при загрузке. Для VST3-бандла выберите двоичный файл из Contents/x86_64-win. Доступны родной редактор GUI, обход и изменение порядка. В модулях с несколькими классами выбирается первый подходящий эффект. Поддержаны VST2 processReplacing с моно/стерео и эффекты VST3. Инструменты и MIDI-маршрутизация в интерфейс не включены.

Плагины работают внутри процесса. Сбой нативного плагина может завершить приложение. Используйте доверенные плагины и данные состояний. При импорте и повторном запуске Sonora оставляет VST отключёнными до явного выбора локального файла через «Подключить». Бинарные файлы в JSON не входят.

Настройки хранятся в `%LOCALAPPDATA%\Sonora\Profiles`, отдельно для каждого идентификатора входа. Параметры устройств, мониторинга и Mute хранятся в `devices.json`. Изменения автоматически сохраняются после короткой паузы, при сворачивании в трей, смене входа, выходе и штатном завершении сеанса Windows. При смене системного входа загружается профиль нового устройства. В «Настройках» можно сохранить, импортировать или экспортировать JSON. Допустимый размер файла до 64 МиБ, состояния одного плагина до 16 МиБ. Импорт заменяет текущую цепочку. Сохраните нужную копию перед импортом.

### Сборка и тестирование

Для сборки нужны файлы `models/FIFINE_AM8.glb` и `models/HyperX_QuadCast_2.glb`. Проект встраивает их вместе с текстурами в `Core.Graphics.dll`. Рядом с готовой программой отдельная папка моделей не нужна. Флаг `--models` у тестового приложения проверяет сцены в DirectX без открытия микрофона и сохраняет снимки в `artifacts`.

Установите .NET SDK 8 x64. Выполните в PowerShell из корня проекта.

```powershell
dotnet restore Sonora.sln --locked-mode
dotnet build Sonora.sln -c Release --no-restore -warnaserror
dotnet run --project Tests -c Release --no-build
dotnet run --project UI.WPF -c Release --no-build
dotnet publish UI.WPF -c Release -r win-x64 --self-contained true -o artifacts/Sonora-1.5.0-win-x64 -p:DebugType=None -p:DebugSymbols=false
```

Для создания установщика выполните `ISCC.exe build\Sonora.iss` из Inno Setup 6.7.3 после публикации. Шаблон проверки для GitHub Actions находится в `build/windows-ci.yml`. Чтобы включить его, поместите файл в `.github/workflows/`.

Для официального выпуска на машине издателя с ключом Windows CNG выполните в PowerShell 7 `./build/Sign-Update.ps1 -Version 1.5.0`, затем `dotnet run --project Tests -c Release --no-build -- --verify-setup`. Выложите установщик и соответствующий файл `.exe.sig` в GitHub Releases под тегом `v1.5.0`. Для следующих версий замените номер во всех командах. Это отдельная подпись механизма обновления. Установщик не имеет подписи Windows Authenticode. Закрытый ключ хранится у издателя. Для независимого форка смените репозиторий и открытый ключ в `ReleaseClient.cs` и имя ключа в скрипте перед созданием своего ключа через `-CreateKey`. Для смены ключа у существующих клиентов потребуется переходная версия, подписанная прежним ключом, или ручная установка.

Тест `--exclusive-cable` передаёт нулевые буферы в свободный VB-CABLE. На Windows сборки 20348 и новее `--check-isolation` сравнивает [захват звука тестового процесса](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/) через общий микшер и в режиме изоляции. Тест использует небольшую постоянную цифровую метку без открытия микрофона. После публикации `--verify-release` проверяет загрузку из GitHub без запуска загруженного файла.

Для аппаратной проверки используйте команду ниже в интерактивном сеансе Windows с доступом к устройствам и DirectX. Откроются тестовые окна. Параметр `--devices` проверяет перечисление, `--probe` инициализирует Shared без начала захвата, `--ui` проверяет привязки и смену моделей. Снимки в artifacts могут содержать локальные имена устройств.

```powershell
dotnet run --project Tests -c Release --no-build -- --devices --probe --ui
dotnet run --project Tests -c Release --no-build -- --driver-check --deck-check "C:\Program Files (x86)\fifine Control Deck\node\node20.exe"
```

Целевая сквозная задержка 10–15 мс зависит от драйверов, периода WASAPI, кабеля и плагинов. Для проверки измерьте время от известного импульса на входе до его появления на парном выходе. Время вычисления DSP и размер буфера отдельно не показывают полную задержку. Проверяйте используемые плагины и кабель на целевой машине.

<a id="en"></a>
## English

Sonora is a Windows x64 microphone processor with a Russian-language WPF interface. It uses event-driven WASAPI capture, a floating-point mono DSP chain and separate outputs for a virtual cable and headphones. The app does not record audio files.

For Discord screen sharing, turn off **Мониторинг себя** on the presenter's PC and leave **Изолировать голос от звука демонстрации** enabled in Settings. Sonora opens the virtual cable in exclusive mode to keep its stream out of the shared mix. When the cable is busy or unsupported, streaming stops until the conflict is resolved or the user explicitly selects shared mode.

Sonora checks the latest stable GitHub release on startup. **Настройки → Проверить обновления** repeats this check. Updates require a valid publisher signature and matching SHA-256. Installation waits for streaming to stop and relaunches the app with capture off.

### Getting started

1. Quit older versions. Run the unsigned per-user setup or extract the entire self-contained folder and run `Sonora.exe`. Both downloads include the .NET 8 runtime.
2. If no bridge is installed, click **Запустить установщик VB-CABLE** to open the bundled VB-Audio setup after Windows elevation. Review the license, choose **Install Driver**, then restart Windows. For analysis or monitoring only, select **Продолжить без моста**. The unchanged VB-CABLE package is donationware from [www.vb-cable.com](https://www.vb-cable.com/). Contributions are welcome. See [setup, removal and distribution](Assets/Drivers/VirtualAudio/README.md).
3. Open **Студия**, choose your physical microphone, and start with Shared at 48 kHz. Use headphones at low volume before enabling **Мониторинг себя** to avoid feedback. **Тест** processes a silent-to-the-room synthetic test signal while idle or reports live levels during capture.
4. Press **Начать эфир** to start. **Mute** silences both outputs. A device or sample-rate change stops the stream. Toggling monitoring briefly restarts it. Exclusive capture needs native 24-bit PCM at 44.1 or 48 kHz. Shared mode permits Windows format conversion.
5. Under **Настройки**, refresh the endpoints and choose the cable's playback side, for example **CABLE Input**. Select the corresponding recording side, **CABLE Output**, as the Discord input or OBS Audio Input Capture source. Verify the receiving meter and avoid duplicate physical and virtual inputs in OBS. Route VoiceMeeter through the appropriate recording bus. Sonora uses unity stream volume without changing Windows master volume or the endpoint mix format.

### Tray and FIFINE Control Deck

Closing the window keeps the audio engine running. Click the tray icon to restore the window or right-click for live, mute and exit commands. Toggle sign-in startup in **Настройки**. A new session always starts with capture off.

Use the setup option or extract the FIFINE zip into `%APPDATA%\HotSpot\StreamDock\plugins`. Restart FIFINE Control Deck 3.10 and assign **Sonora → Эфир** to a free key. Keep Sonora 1.1.0 or later running. The action toggles Sonora's microphone processing and shows the current state. OBS broadcasting is controlled separately. Audio stays in Sonora. The plug-in uses the bundled FIFINE Node.js 20 runtime and a current-user named pipe.

### Processing and profiles

In **Пресеты**, select a voicing and click **Применить**. The two **Студия** profiles for condenser and dynamic microphones enable hum removal, spectral noise reduction and gating before gain. Raise the Noise Gate threshold in **Динамика** if headphone bleed opens the gate during pauses. Lower it if quiet words get cut off. Loud sounds overlapping speech can remain audible. The other thirteen variants bypass noise suppression. Lower headphone volume before trying **Очень громкий**. All presets bypass VST processing while retaining the rack, device selections, mute, monitoring, rate and lighting. **Вернуть свой звук** restores the original sound and module order from a per-input backup, including after a restart.

The two **Союз 017** presets take inspiration from the 017 TUBE. Each uses its own source compensation, EQ, gain, de-essing and compression. Start with normal gain. Speak slightly off-axis into the end of the FIFINE AM8 from 8–12 cm away. For HyperX QuadCast 2 select cardioid and speak into the front from 15–20 cm away.

Select **Сбросить раздел** beside **Тест** to restore the current tab's defaults. Click **Отменить сброс** in the same place before editing or leaving the tab to undo. Device selections, mute, startup and module order stay unchanged. Resetting VST clears the rack and scan results while keeping the files on disk. A monitoring or audio format change restarts a running stream. Reconnect VST effects after a sample rate change or undo the reset. **Сбросить весь профиль** in Settings resets the whole microphone profile after confirmation.

Drag the bottom cards to reorder modules and toggle each one to bypass it. The final sample-peak limiter always remains enabled. The preamp includes gain and 0–200% boost. The ten-band parametric EQ supports draggable points, cutoff filters, shelves, bell filters, Q and a 2048-point output FFT. Drag knobs vertically or use the wheel and arrow keys. Hold Shift for fine adjustment.

Dynamics include adaptive spectral noise reduction, 50/60 Hz harmonic rejection, de-essing, a gate and a soft-knee compressor. Spectral processing adds 256 samples of delay. End-to-end latency depends on the device, WASAPI period, virtual cable and plug-ins. The 10–15 ms goal requires a physical loopback measurement on the target setup.

Enable Modeling to combine AM8 or QuadCast source compensation with SM7B, PodMic, U87 Ai, C-800G or Soyuz017Tube voicing, proximity, saturation and wet/dry mix. Curves are approximate tonal designs. The chart shows the linear response. Use **Своя кривая / сброс** to edit a copy of the target filters or reset them. Selecting another target clears the custom bands. RGB changes affect the 3D preview only. Right-drag to orbit and scroll to zoom.

In **VST-плагины**, scan a dedicated x64 effects folder, select an effect and add it. Scanning lists candidate files without executing them. Use the GUI button for the native editor. The rack supports mono/stereo VST2 processReplacing and VST3 audio effects. The first compatible effect class is selected for multi-class modules. Plug-ins run in process and can crash the host. Load only trusted binaries and state data.

Each input endpoint gets its own JSON profile under `%LOCALAPPDATA%\Sonora\Profiles`. Profiles save after edits, on closing to tray, on device changes and on normal shutdown. Use **Настройки** to save, import and export settings, custom curves and plug-in data. Import replaces the current chain. Export a backup first. Imported or reloaded plug-ins stay disconnected until you explicitly select the matching local binary with **Подключить**. Limits are 64 MiB per JSON file and 16 MiB per plug-in state.

### Build and verification

Install the .NET 8 x64 SDK on Windows. Run the PowerShell build block above. The default test executable checks DSP, FFT, allocations, serialization, invalid inputs, USB identification and VST3 preset encoding without accessing hardware. On an interactive desktop, add `--devices --probe --ui` for endpoint enumeration, shared-mode initialization without recording, window rendering and repeated model switching. Screenshots under artifacts can include local device names. Test physical latency, plug-in editors, driver servicing and routing on compatible hardware before release.

| Project | Responsibility |
| --- | --- |
| Core.Audio | WASAPI, DSP, analyzer and preset validation |
| Core.VST | Effect rack, VST2 interop, adapted NAudio VST3 host |
| Core.Hardware | Endpoint notifications, WMI and USB matching, optional MSI setup |
| Core.Graphics | Procedural meshes, PBR materials, lighting and DirectX lifetime |
| UI.WPF | Views, view models, custom controls and native editor windows |
| Tests | Offline verification and opt-in desktop checks |
