using System.IO;

namespace ConverterioDesktop.Services;

public sealed record LanguageOption(string Code, string NativeName, string ShortCode)
{
    public override string ToString() => $"{ShortCode} — {NativeName}";
}

public sealed class LocalizationService
{
    public static LocalizationService Instance { get; } = new();

    public static readonly IReadOnlyList<LanguageOption> Languages =
    [
        new("ru", "Русский", "RU"),
        new("en", "English", "EN"),
        new("es", "Español", "ES"),
        new("fr", "Français", "FR"),
        new("hi", "हिन्दी", "HI"),
        new("pt", "Português", "PT"),
    ];

    public string CurrentCode { get; private set; } = "ru";
    public event Action? LanguageChanged;

    private static string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ConverterioDesktop",
        "language.txt");

    public LocalizationService()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var saved = File.ReadAllText(ConfigPath).Trim().ToLowerInvariant();
                if (Languages.Any(l => l.Code == saved))
                    CurrentCode = saved;
            }
        }
        catch { }
    }

    public void SetLanguage(string code, bool persist = true)
    {
        var norm = NormalizeCode(code);
        if (string.Equals(CurrentCode, norm, StringComparison.OrdinalIgnoreCase))
            return;

        CurrentCode = norm;
        if (persist)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
                File.WriteAllText(ConfigPath, norm);
            }
            catch { }
        }
        LanguageChanged?.Invoke();
    }

    public static string NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "ru";
        var c = code.Trim().ToLowerInvariant();
        if (c.Length > 2) c = c[..2];
        return Languages.Any(l => l.Code == c) ? c : "en";
    }

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        if (Strings.TryGetValue(key, out var map))
        {
            if (map.TryGetValue(CurrentCode, out var value)) return value;
            if (map.TryGetValue("en", out var fallback)) return fallback;
        }
        return key;
    }

    public string Format(string key, params object[] args)
    {
        try { return string.Format(Get(key), args); }
        catch { return Get(key); }
    }

    private static Dictionary<string, string> L(string ru, string en, string es, string fr, string hi, string pt) => new()
    {
        ["ru"] = ru,
        ["en"] = en,
        ["es"] = es,
        ["fr"] = fr,
        ["hi"] = hi,
        ["pt"] = pt
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Strings = new()
    {
        // === Menus ===
        ["menu_file"] = L("Файл", "File", "Archivo", "Fichier", "फ़ाइल", "Arquivo"),
        ["menu_add_files"] = L("Добавить файлы...\tCtrl+O", "Add files...\tCtrl+O", "Añadir archivos...\tCtrl+O", "Ajouter des fichiers...\tCtrl+O", "फ़ाइलें जोड़ें...\tCtrl+O", "Adicionar arquivos...\tCtrl+O"),
        ["menu_add_folder"] = L("Добавить папку...", "Add folder...", "Añadir carpeta...", "Ajouter un dossier...", "फ़ोल्डर जोड़ें...", "Adicionar pasta..."),
        ["menu_open_out"] = L("Открыть папку результата", "Open output folder", "Abrir carpeta de salida", "Ouvrir le dossier de sortie", "आउटपुट फ़ोल्डर खोलें", "Abrir pasta de saída"),
        ["menu_choose_out"] = L("Выбрать папку сохранения...", "Choose output folder...", "Elegir carpeta de salida...", "Choisir le dossier de sortie...", "सेव फ़ोल्डर चुनें...", "Escolher pasta de saída..."),
        ["menu_exit"] = L("Выход", "Exit", "Salir", "Quitter", "बाहर निकलें", "Sair"),

        ["menu_edit"] = L("Правка", "Edit", "Editar", "Édition", "संपादित करें", "Editar"),
        ["menu_apply_all"] = L("Применить формат ко всем", "Apply format to all", "Aplicar formato a todos", "Appliquer le format à tous", "सभी पर फ़ॉर्मैट लागू करें", "Aplicar formato a todos"),
        ["menu_reset_status"] = L("Сбросить статусы", "Reset statuses", "Restablecer estados", "Réinitialiser les statuts", "स्थिति रीसेट करें", "Redefinir status"),
        ["menu_remove"] = L("Удалить выбранный\tDel", "Remove selected\tDel", "Eliminar seleccionado\tDel", "Supprimer la sélection\tDel", "चयनित हटाएँ\tDel", "Remover selecionado\tDel"),
        ["menu_clear"] = L("Очистить список", "Clear list", "Limpiar lista", "Vider la liste", "सूची साफ़ करें", "Limpar lista"),

        ["menu_convert"] = L("Конвертация", "Convert", "Convertir", "Convertir", "रूपांतरण", "Converter"),
        ["menu_convert_all"] = L("Конвертировать всё\tCtrl+Enter", "Convert all\tCtrl+Enter", "Convertir todo\tCtrl+Enter", "Tout convertir\tCtrl+Enter", "सभी कन्वर्ट करें\tCtrl+Enter", "Converter tudo\tCtrl+Enter"),
        ["menu_convert_one"] = L("Конвертировать выбранный", "Convert selected", "Convertir seleccionado", "Convertir la sélection", "चयनित कन्वर्ट करें", "Converter selecionado"),
        ["menu_stop"] = L("Остановить\tEsc", "Stop\tEsc", "Detener\tEsc", "Arrêter\tEsc", "रोकें\tEsc", "Parar\tEsc"),
        ["menu_check_tgs"] = L("Проверить выбранный TGS", "Validate selected TGS", "Validar TGS seleccionado", "Valider le TGS sélectionné", "चयनित TGS जाँचें", "Validar TGS selecionado"),

        ["menu_presets"] = L("Пресеты", "Presets", "Ajustes", "Préréglages", "प्रीसेट", "Predefinições"),
        ["menu_tools"] = L("Инструменты", "Tools", "Herramientas", "Outils", "उपकरण", "Ferramentas"),
        ["menu_open_cli"] = L("Открыть CLI-терминал", "Open CLI terminal", "Abrir terminal CLI", "Ouvrir le terminal CLI", "CLI टर्मिनल खोलें", "Abrir terminal CLI"),
        ["menu_language"] = L("Язык", "Language", "Idioma", "Langue", "भाषा", "Idioma"),
        ["menu_help"] = L("Справка", "Help", "Ayuda", "Aide", "सहायता", "Ajuda"),
        ["menu_about"] = L("О программе Converterio Desktop...", "About Converterio Desktop...", "Acerca de Converterio Desktop...", "À propos de Converterio Desktop...", "Converterio Desktop के बारे में...", "Sobre o Converterio Desktop..."),

        // === Toolbar ===
        ["btn_add_files"] = L("Добавить файлы", "Add files", "Añadir archivos", "Ajouter fichiers", "फ़ाइलें जोड़ें", "Adicionar arquivos"),
        ["btn_folder"] = L("Папка...", "Folder...", "Carpeta...", "Dossier...", "फ़ोल्डर...", "Pasta..."),
        ["btn_remove"] = L("Удалить", "Remove", "Eliminar", "Supprimer", "हटाएँ", "Remover"),
        ["btn_clear"] = L("Очистить", "Clear", "Limpiar", "Vider", "साफ़ करें", "Limpar"),
        ["lbl_format"] = L("Формат:", "Format:", "Formato:", "Format :", "फ़ॉर्मैट:", "Formato:"),
        ["btn_apply_all"] = L("Ко всем", "To all", "A todos", "À tous", "सभी को", "A todos"),
        ["tip_apply_all"] = L("Назначить выбранный формат всем файлам в списке", "Apply selected format to all queued files", "Aplicar el formato seleccionado a todos", "Appliquer le format à tous les fichiers", "चयनित फ़ॉर्मैट सभी फ़ाइलों पर लागू करें", "Aplicar formato a todos os arquivos"),
        ["ffmpeg_ready"] = L("FFmpeg готов", "FFmpeg ready", "FFmpeg listo", "FFmpeg prêt", "FFmpeg तैयार", "FFmpeg pronto"),
        ["ffmpeg_missing"] = L("Нет FFmpeg", "FFmpeg missing", "Falta FFmpeg", "FFmpeg absent", "FFmpeg नहीं मिला", "FFmpeg ausente"),

        // === Categories ===
        ["cat_all"] = L("Все форматы", "All formats", "Todos los formatos", "Tous les formats", "सभी फ़ॉर्मैट", "Todos os formatos"),
        ["cat_image"] = L("Изображения", "Images", "Imágenes", "Images", "छवियाँ", "Imagens"),
        ["cat_video"] = L("Видео и GIF", "Video & GIF", "Video y GIF", "Vidéo & GIF", "वीडियो और GIF", "Vídeo e GIF"),
        ["cat_sticker"] = L("Стикеры TGS", "TGS Stickers", "Stickers TGS", "Stickers TGS", "TGS स्टिकर", "Stickers TGS"),
        ["cat_audio"] = L("Аудио", "Audio", "Audio", "Audio", "ऑडियो", "Áudio"),

        // === Queue table columns ===
        ["col_file"] = L("Файл", "File", "Archivo", "Fichier", "फ़ाइल", "Arquivo"),
        ["col_conversion"] = L("Конвертация", "Conversion", "Conversión", "Conversion", "रूपांतरण", "Conversão"),
        ["col_params"] = L("Параметры", "Size / Info", "Dimensiones", "Dimensions", "आकार / विवरण", "Dimensões"),
        ["col_size"] = L("Размер", "File size", "Tamaño", "Taille", "फ़ाइल आकार", "Tamanho"),
        ["col_status"] = L("Статус", "Status", "Estado", "Statut", "स्थिति", "Status"),

        // === Empty dropzone ===
        ["empty_title"] = L("Перетащите файлы сюда", "Drop files here", "Arrastra archivos aquí", "Déposez des fichiers ici", "फ़ाइलें यहाँ छोड़ें", "Arraste arquivos aqui"),
        ["empty_sub"] = L("или нажмите «Добавить файлы» на верхней панели", "or click \"Add files\" on the toolbar above", "o pulsa \"Añadir archivos\" en la barra superior", "ou cliquez sur « Ajouter fichiers » en haut", "या ऊपर टूलबार पर \"फ़ाइलें जोड़ें\" क्लिक करें", "ou clique em \"Adicionar arquivos\" acima"),
        ["btn_pick_files"] = L("Выбрать файлы...", "Choose files...", "Elegir archivos...", "Choisir des fichiers...", "फ़ाइलें चुनें...", "Escolher arquivos..."),
        ["drop_overlay"] = L("Отпустите файлы, чтобы добавить их в список", "Release files to add them to the queue", "Suelta los archivos para añadirlos", "Relâchez les fichiers pour les ajouter", "सूची में जोड़ने के लिए फ़ाइलें छोड़ें", "Solte os arquivos para adicionar à fila"),

        // === Preview & Presets ===
        ["hdr_preview"] = L("Предпросмотр", "Preview", "Vista previa", "Aperçu", "पूर्वावलोकन", "Prévia"),
        ["chk_alpha"] = L("Альфа", "Alpha", "Alfa", "Alpha", "अल्फ़ा", "Alfa"),
        ["no_file_selected"] = L("Файл не выбран", "No file selected", "Ningún archivo", "Aucun fichier", "कोई फ़ाइल नहीं चुनी गई", "Nenhum arquivo selecionado"),
        ["select_file_hint"] = L("Выберите файл в списке слева", "Select a file from the list", "Selecciona un archivo en la lista", "Sélectionnez un fichier dans la liste", "बाएँ सूची से कोई फ़ाइल चुनें", "Selecione um arquivo na lista"),
        ["audio_file_label"] = L("Аудиофайл ♪", "Audio file ♪", "Archivo de audio ♪", "Fichier audio ♪", "ऑडियो फ़ाइल ♪", "Arquivo de áudio ♪"),
        ["no_preview_label"] = L("Нет предпросмотра", "No preview", "Sin vista previa", "Pas d'aperçu", "कोई पूर्वावलोकन नहीं", "Sem prévia"),
        ["btn_convert_one"] = L("Конвертировать этот", "Convert this", "Convertir este", "Convertir celui-ci", "इसे कन्वर्ट करें", "Converter este"),
        ["btn_show_file"] = L("Показать", "Show", "Mostrar", "Afficher", "दिखाएँ", "Mostrar"),
        ["hdr_presets"] = L("Быстрые пресеты", "Quick Presets", "Ajustes rápidos", "Préréglages rapides", "त्वरित प्रीसेट", "Predefinições rápidas"),

        // === Settings tabs ===
        ["tab_general"] = L("Основные", "General", "General", "Général", "सामान्य", "Geral"),
        ["tab_video_audio"] = L("Видео и аудио", "Video & Audio", "Video y audio", "Vidéo & audio", "वीडियो और ऑडियो", "Vídeo e áudio"),
        ["tab_tgs"] = L("Стикеры TGS (Telegram)", "TGS Stickers (Telegram)", "Stickers TGS (Telegram)", "Stickers TGS (Telegram)", "TGS स्टिकर (Telegram)", "Stickers TGS (Telegram)"),
        ["tab_log"] = L("Лог", "Log", "Registro", "Journal", "लॉग", "Log"),

        // === General tab ===
        ["lbl_save_to"] = L("Сохранять в:", "Save to:", "Guardar en:", "Enregistrer dans :", "यहाँ सहेजें:", "Salvar em:"),
        ["out_subfolder"] = L("Подпапку /converted", "Subfolder /converted", "Subcarpeta /converted", "Sous-dossier /converted", "सबफ़ोल्डर /converted", "Subpasta /converted"),
        ["out_same"] = L("Рядом с исходником", "Same as source", "Junto al original", "Même dossier que la source", "मूल फ़ोल्डर में", "Mesma pasta do original"),
        ["out_custom"] = L("Указанную папку...", "Custom folder...", "Carpeta personalizada...", "Dossier personnalisé...", "कस्टम फ़ोल्डर...", "Pasta personalizada..."),
        ["lbl_folder_name"] = L("Папка / имя:", "Folder / path:", "Carpeta / ruta:", "Dossier / chemin :", "फ़ोल्डर / पथ:", "Pasta / caminho:"),
        ["btn_browse"] = L("Обзор...", "Browse...", "Examinar...", "Parcourir...", "ब्राउज़...", "Procurar..."),
        ["lbl_conflict"] = L("При совпадении:", "On conflict:", "Si existe:", "Si le fichier existe :", "टकराव होने पर:", "Se já existir:"),
        ["ov_rename"] = L("Переименовать (_1)", "Rename (_1)", "Renombrar (_1)", "Renommer (_1)", "नाम बदलें (_1)", "Renomear (_1)"),
        ["ov_overwrite"] = L("Перезаписать", "Overwrite", "Sobrescribir", "Écraser", "ओवरराइट करें", "Sobrescrever"),
        ["ov_skip"] = L("Пропустить", "Skip", "Omitir", "Ignorer", "छोड़ें", "Ignorar"),
        ["lbl_suffix"] = L("Суффикс:", "Suffix:", "Sufijo:", "Suffixe :", "प्रत्यय:", "Sufixo:"),
        ["lbl_resize"] = L("Размер:", "Resize:", "Tamaño:", "Taille :", "आकार बदलें:", "Tamanho:"),
        ["rz_orig"] = L("Исходный", "Original", "Original", "Original", "मूल", "Original"),
        ["rz_512"] = L("До 512px (стикеры)", "Fit 512px (stickers)", "Hasta 512px (stickers)", "Max 512px (stickers)", "512px तक (स्टिकर)", "Até 512px (stickers)"),
        ["rz_1080"] = L("До 1080p (1920×1080)", "Fit 1080p (1920×1080)", "Hasta 1080p (1920×1080)", "Max 1080p (1920×1080)", "1080p तक (1920×1080)", "Até 1080p (1920×1080)"),
        ["rz_720"] = L("До 720p (1280×720)", "Fit 720p (1280×720)", "Hasta 720p (1280×720)", "Max 720p (1280×720)", "720p तक (1280×720)", "Até 720p (1280×720)"),
        ["rz_480"] = L("До 480p (854×480)", "Fit 480p (854×480)", "Hasta 480p (854×480)", "Max 480p (854×480)", "480p तक (854×480)", "Até 480p (854×480)"),
        ["rz_custom"] = L("Свой размер (Ш×В)", "Custom size (W×H)", "Personalizado (An×Al)", "Personnalisé (L×H)", "कस्टम आकार (W×H)", "Personalizado (L×A)"),
        ["lbl_wh"] = L("Ш × В (px):", "W × H (px):", "An × Al (px):", "L × H (px) :", "W × H (px):", "L × A (px):"),
        ["chk_aspect"] = L("Пропорции", "Keep aspect", "Proporción", "Proportions", "अनुपात रखें", "Proporção"),
        ["lbl_quality"] = L("Качество:", "Quality:", "Calidad:", "Qualité :", "गुणवत्ता:", "Qualidade:"),
        ["chk_keep_alpha"] = L("Прозрачность (Alpha)", "Keep alpha", "Mantener alfa", "Conserver l'alpha", "अल्फ़ा रखें", "Manter alfa"),

        // === Video & Audio tab ===
        ["lbl_crf"] = L("CRF (сжат.):", "CRF (comp.):", "CRF (comp.):", "CRF (comp.) :", "CRF (संपी.):", "CRF (comp.):"),
        ["lbl_fps"] = L("FPS:", "FPS:", "FPS:", "FPS :", "FPS:", "FPS:"),
        ["fps_source"] = L("Как в исходнике", "Same as source", "Igual al original", "Comme la source", "मूल जैसा", "Igual ao original"),
        ["lbl_vbitrate"] = L("Битрейт к/с:", "Video kbps:", "Bitrate vídeo:", "Débit vidéo :", "वीडियो kbps:", "Bitrate vídeo:"),
        ["lbl_abitrate"] = L("Битрейт аудио:", "Audio bitrate:", "Bitrate audio:", "Débit audio :", "ऑडियो बिटरेट:", "Bitrate áudio:"),
        ["chk_strip_audio"] = L("Удалить звук (-an)", "Strip audio (-an)", "Quitar audio (-an)", "Supprimer l'audio (-an)", "ऑडियो हटाएँ (-an)", "Remover áudio (-an)"),
        ["chk_loop_gif"] = L("Зациклить GIF / WebP", "Loop GIF / WebP", "Repetir GIF / WebP", "Boucler GIF / WebP", "GIF / WebP लूप करें", "Repetir GIF / WebP"),
        ["chk_faststart"] = L("FastStart для MP4 / MOV", "FastStart for MP4 / MOV", "FastStart para MP4 / MOV", "FastStart pour MP4 / MOV", "MP4 / MOV FastStart", "FastStart para MP4 / MOV"),
        ["lbl_trim_start"] = L("Обрезка с (с):", "Trim start (s):", "Inicio (s):", "Début (s) :", "शुरू (सेकंड):", "Início (s):"),
        ["lbl_trim_end"] = L("Обрезка до:", "Trim end (s):", "Fin (s):", "Fin (s) :", "अंत (सेकंड):", "Fim (s):"),
        ["lbl_jpg_bg"] = L("Фон для JPG:", "JPG matte:", "Fondo JPG:", "Fond JPG :", "JPG पृष्ठभूमि:", "Fundo JPG:"),
        ["bg_white"] = L("Белый (#FFFFFF)", "White (#FFFFFF)", "Blanco (#FFFFFF)", "Blanc (#FFFFFF)", "सफ़ेद (#FFFFFF)", "Branco (#FFFFFF)"),
        ["bg_black"] = L("Чёрный (#000000)", "Black (#000000)", "Negro (#000000)", "Noir (#000000)", "काला (#000000)", "Preto (#000000)"),
        ["bg_gray"] = L("Серый (#808080)", "Gray (#808080)", "Gris (#808080)", "Gris (#808080)", "ग्रे (#808080)", "Cinza (#808080)"),

        // === TGS tab ===
        ["lbl_tgs_colors"] = L("Цветов палитры:", "Palette colors:", "Colores paleta:", "Couleurs palette :", "पैलेट रंग:", "Cores da paleta:"),
        ["lbl_tgs_detail"] = L("Детализация:", "Detail:", "Detalle:", "Détail :", "विवरण:", "Detalhe:"),
        ["lbl_tgs_grid"] = L("Сетка трассир.:", "Trace grid:", "Cuadrícula:", "Grille tracé :", "ट्रेस ग्रिड:", "Grade de traço:"),
        ["lbl_tgs_fps"] = L("FPS стикера:", "Sticker FPS:", "FPS sticker:", "FPS sticker :", "स्टिकर FPS:", "FPS sticker:"),
        ["tgs_fps_30"] = L("30 fps (рекомендуется)", "30 fps (recommended)", "30 fps (recomendado)", "30 fps (recommandé)", "30 fps (अनुशंसित)", "30 fps (recomendado)"),
        ["tgs_fps_60"] = L("60 fps (плавнее)", "60 fps (smoother)", "60 fps (más fluido)", "60 fps (plus fluide)", "60 fps (ज़्यादा स्मूथ)", "60 fps (mais suave)"),
        ["lbl_tgs_step"] = L("Шаг кадров:", "Frame step:", "Paso fotogr.:", "Pas d'images :", "फ़्रेम चरण:", "Passo de quadros:"),
        ["tgs_step_1"] = L("Каждый кадр (1)", "Every frame (1)", "Cada fotograma (1)", "Chaque image (1)", "हर फ़्रेम (1)", "Cada quadro (1)"),
        ["tgs_step_2"] = L("Каждый 2-й кадр (2)", "Every 2nd frame (2)", "Cada 2.º fotogr. (2)", "1 image sur 2 (2)", "हर दूसरा फ़्रेम (2)", "A cada 2 quadros (2)"),
        ["tgs_step_3"] = L("Каждый 3-й кадр (3)", "Every 3rd frame (3)", "Cada 3.er fotogr. (3)", "1 image sur 3 (3)", "हर तीसरा फ़्रेम (3)", "A cada 3 quadros (3)"),
        ["tgs_step_4"] = L("Каждый 4-й кадр (4)", "Every 4th frame (4)", "Cada 4.º fotogr. (4)", "1 image sur 4 (4)", "हर चौथा फ़्रेम (4)", "A cada 4 quadros (4)"),
        ["chk_tgs_auto64"] = L("Авто-сжатие под 64 КБ", "Auto-optimize under 64 KB", "Auto-optimizar < 64 KB", "Auto-optimiser < 64 Ko", "64 KB से कम ऑटो-ऑप्टिमाइज़", "Auto-otimizar < 64 KB"),
        ["lbl_tgs_limit"] = L("Лимит Telegram: 64 КБ", "Telegram limit: 64 KB", "Límite Telegram: 64 KB", "Limite Telegram : 64 Ko", "Telegram सीमा: 64 KB", "Limite Telegram: 64 KB"),
        ["tgs_hint_default"] = L("Создаёт чистый векторный Lottie TGS без встроенных растровых картинок.", "Creates pure vector Lottie TGS with no embedded raster images.", "Crea Lottie TGS vectorial puro sin imágenes ráster.", "Crée un Lottie TGS vectoriel pur sans image raster.", "बिना रास्टर छवि के शुद्ध वेक्टर Lottie TGS बनाता है।", "Cria Lottie TGS vetorial puro sem imagens raster."),

        // === Log tab & bottom bar ===
        ["btn_copy"] = L("Копировать", "Copy", "Copiar", "Copier", "कॉपी करें", "Copiar"),
        ["btn_open_folder"] = L("Открыть папку", "Open folder", "Abrir carpeta", "Ouvrir dossier", "फ़ोल्डर खोलें", "Abrir pasta"),
        ["btn_stop"] = L("Стоп", "Stop", "Detener", "Arrêter", "रोकें", "Parar"),
        ["btn_convert"] = L("Конвертировать", "Convert", "Convertir", "Convertir", "कन्वर्ट करें", "Converter"),

        // === Status messages ===
        ["status_ready"] = L("Готов. Перетащите файлы или нажмите «Добавить файлы».", "Ready. Drop files or click \"Add files\".", "Listo. Arrastra archivos o pulsa \"Añadir archivos\".", "Prêt. Déposez des fichiers ou cliquez sur « Ajouter fichiers ».", "तैयार। फ़ाइलें छोड़ें या \"फ़ाइलें जोड़ें\" क्लिक करें।", "Pronto. Arraste arquivos ou clique em \"Adicionar arquivos\"."),
        ["status_added_probing"] = L("Добавлено файлов: {0}. Чтение параметров...", "Added files: {0}. Reading metadata...", "Archivos añadidos: {0}. Leyendo metadatos...", "Fichiers ajoutés : {0}. Lecture des métadonnées...", "जोड़ी गई फ़ाइलें: {0}. विवरण पढ़ा जा रहा है...", "Arquivos adicionados: {0}. Lendo metadados..."),
        ["status_ready_count"] = L("Готов к конвертации. Файлов в списке: {0}.", "Ready to convert. Files in queue: {0}.", "Listo para convertir. Archivos en cola: {0}.", "Prêt à convertir. Fichiers en file : {0}.", "कन्वर्ट करने को तैयार। सूची में फ़ाइलें: {0}।", "Pronto para converter. Arquivos na fila: {0}."),
        ["status_applied_all"] = L("Формат {0} применён ко всем файлам ({1}).", "Format {0} applied to all files ({1}).", "Formato {0} aplicado a todos ({1}).", "Format {0} appliqué à tous ({1}).", "फ़ॉर्मैट {0} सभी फ़ाइलों ({1}) पर लागू।", "Formato {0} aplicado a todos ({1})."),
        ["status_preset_applied"] = L("Применён пресет: {0}", "Preset applied: {0}", "Ajuste aplicado: {0}", "Préréglage appliqué : {0}", "प्रीसेट लागू: {0}", "Predefinição aplicada: {0}"),
        ["status_done_summary"] = L("Готово! Успешно: {0}", "Done! Succeeded: {0}", "¡Listo! Completados: {0}", "Terminé ! Réussis : {0}", "पूर्ण! सफल: {0}", "Concluído! Sucesso: {0}"),
        ["status_errors_suffix"] = L(", ошибок: {0}", ", errors: {0}", ", errores: {0}", ", erreurs : {0}", ", त्रुटियाँ: {0}", ", erros: {0}"),
        ["status_stopped"] = L("Конвертация остановлена.", "Conversion stopped.", "Conversión detenida.", "Conversion arrêtée.", "रूपांतरण रोका गया।", "Conversão parada."),
        ["status_cleared"] = L("Список очищен.", "Queue cleared.", "Lista vaciada.", "Liste vidée.", "सूची साफ़ की गई।", "Lista limpa."),
        ["status_no_out_dir"] = L("Папка результата ещё не создана — сначала сконвертируйте файл.", "Output folder does not exist yet — convert a file first.", "La carpeta de salida aún no existe.", "Le dossier de sortie n'existe pas encore.", "आउटपुट फ़ोल्डर अभी नहीं बना है।", "A pasta de saída ainda não existe."),
        ["same_dir_placeholder"] = L("(рядом с исходным файлом)", "(same folder as source)", "(misma carpeta que el original)", "(même dossier que la source)", "(मूल फ़ोल्डर में)", "(mesma pasta do original)"),
        ["job_waiting"] = L("Готов", "Ready", "Listo", "Prêt", "तैयार", "Pronto"),
        ["no_supported_files"] = L("В выбранной папке не найдено поддерживаемых файлов.", "No supported files found in the selected folder.", "No se encontraron archivos compatibles en la carpeta.", "Aucun fichier pris en charge dans ce dossier.", "चयनित फ़ोल्डर में कोई समर्थित फ़ाइल नहीं मिली।", "Nenhum arquivo compatível na pasta selecionada."),
        ["tgs_select_hint"] = L("Выберите .TGS файл или файл, уже сконвертированный в .TGS.", "Select a .TGS file or a job already converted to .TGS.", "Selecciona un archivo .TGS o ya convertido a .TGS.", "Sélectionnez un fichier .TGS ou déjà converti en .TGS.", "कोई .TGS फ़ाइल चुनें या पहले से कन्वर्ट की गई .TGS चुनें।", "Selecione um arquivo .TGS ou já convertido em .TGS."),
        ["dlg_open_files"] = L("Выберите файлы для конвертации", "Select files to convert", "Seleccionar archivos para convertir", "Sélectionner des fichiers à convertir", "कन्वर्ट करने हेतु फ़ाइलें चुनें", "Selecionar arquivos para converter"),
        ["dlg_open_folder"] = L("Выберите папку с файлами", "Select a folder with files", "Seleccionar carpeta con archivos", "Sélectionner un dossier", "फ़ाइलों वाला फ़ोल्डर चुनें", "Selecionar pasta com arquivos"),
        ["dlg_save_folder"] = L("Выберите папку сохранения результатов", "Select output folder", "Seleccionar carpeta de salida", "Sélectionner le dossier de sortie", "आउटपुट फ़ोल्डर चुनें", "Selecionar pasta de saída"),
        ["cli_missing"] = L("Файл ConverterioCLI.exe не найден рядом с приложением.", "ConverterioCLI.exe was not found next to the application.", "No se encontró ConverterioCLI.exe.", "ConverterioCLI.exe introuvable.", "ConverterioCLI.exe नहीं मिला।", "ConverterioCLI.exe não encontrado."),

        // === About window ===
        ["about_title"] = L("О программе Converterio Desktop", "About Converterio Desktop", "Acerca de Converterio Desktop", "À propos de Converterio Desktop", "Converterio Desktop के बारे में", "Sobre o Converterio Desktop"),
        ["about_subtitle"] = L("Универсальный конвертер • Classic 2000s Edition", "Universal File Converter • Classic 2000s Edition", "Conversor universal • Edición clásica 2000s", "Convertisseur universel • Édition classique 2000s", "यूनिवर्सल फ़ाइल कन्वर्टर • क्लासिक 2000s संस्करण", "Conversor universal • Edição clássica 2000s"),
        ["about_version"] = L("Версия {0} (предыдущая: {1}) • .NET 10 WPF + CLI", "Version {0} (previous: {1}) • .NET 10 WPF + CLI", "Versión {0} (anterior: {1}) • .NET 10 WPF + CLI", "Version {0} (précédente : {1}) • .NET 10 WPF + CLI", "संस्करण {0} (पिछला: {1}) • .NET 10 WPF + CLI", "Versão {0} (anterior: {1}) • .NET 10 WPF + CLI"),
        ["about_desc"] = L("Универсальный десктопный конвертер изображений, видео, анимации, аудио и векторных стикеров Telegram (.TGS), включая консольную CLI-версию.", "Universal desktop converter for images, video, animations, audio, and Telegram vector stickers (.TGS), including a terminal CLI edition.", "Conversor de escritorio para imágenes, video, animaciones, audio y stickers vectoriales Telegram (.TGS), con edición CLI.", "Convertisseur bureau pour images, vidéo, animations, audio et stickers vectoriels Telegram (.TGS), avec version CLI.", "छवियों, वीडियो, एनिमेशन, ऑडियो और Telegram वेक्टर स्टिकर (.TGS) के लिए डेस्कटॉप कन्वर्टर, टर्मिनल CLI संस्करण सहित।", "Conversor desktop para imagens, vídeo, animações, áudio e stickers vetoriais do Telegram (.TGS), incluindo versão CLI."),
        ["about_ffmpeg_ok"] = L("FFmpeg: готов ({0})", "FFmpeg: ready ({0})", "FFmpeg: listo ({0})", "FFmpeg : prêt ({0})", "FFmpeg: तैयार ({0})", "FFmpeg: pronto ({0})"),
        ["about_ffmpeg_missing"] = L("FFmpeg: не найден (поместите tools\\ffmpeg.exe рядом с программой)", "FFmpeg: not found (place tools\\ffmpeg.exe next to the app)", "FFmpeg: no encontrado (coloca tools\\ffmpeg.exe)", "FFmpeg : introuvable (placez tools\\ffmpeg.exe)", "FFmpeg: नहीं मिला (tools\\ffmpeg.exe रखें)", "FFmpeg: não encontrado (coloque tools\\ffmpeg.exe)"),
    };
}
