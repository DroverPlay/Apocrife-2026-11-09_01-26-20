using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Запись одного сокета в файле сохранения сборки.
    /// Ссылка на сокет - по устойчивому идентификатору (id), а не по индексу
    /// в массиве: порядок сокетов в сцене может измениться, и сохранение
    /// не должно "съезжать".
    /// </summary>
    [Serializable]
    public class CarAssemblySocketSaveEntry
    {
        /// <summary>Устойчивый идентификатор сокета.</summary>
        public string id;

        /// <summary>Установлена ли деталь в этом сокете на момент сохранения.</summary>
        public bool installed;
    }

    /// <summary>
    /// Формат файла сохранения состояния сборки автомобиля.
    /// Сделан по образцу InventorySaveFile (Assets/Scripts/Inventory/PlayerInventory.cs):
    /// та же обёртка с номером версии и списком записей, та же сериализация
    /// через JsonUtility и та же папка, что и у inventory.json.
    ///
    /// ВЕРСИЯ 2: добавлены stationId и sceneName - по ним видно, какой
    /// станции принадлежит файл. Старая версия 1 (общий файл на проект)
    /// читается как есть, см. CarAssemblySaveSystem.Load.
    /// </summary>
    [Serializable]
    public class CarAssemblySaveFile
    {
        /// <summary>Версия формата. При изменении формата - увеличиваем.</summary>
        public int version = CarAssemblySaveSystem.SaveVersion;

        /// <summary>
        /// Идентификатор станции, которой принадлежит файл (v2).
        /// Пусто у старых файлов версии 1 - там станция была одна на проект.
        /// </summary>
        public string stationId = string.Empty;

        /// <summary>Имя сцены, в которой находится станция (v2).</summary>
        public string sceneName = string.Empty;

        /// <summary>Номер текущего этапа сборки.</summary>
        public int currentStage = 0;

        /// <summary>Состояние сокетов: что установлено.</summary>
        public List<CarAssemblySocketSaveEntry> sockets = new List<CarAssemblySocketSaveEntry>();
    }

    /// <summary>
    /// Сохранение и загрузка состояния сборки автомобиля в JSON.
    ///
    /// ФАЙЛЫ СОХРАНЕНИЯ (рядом с inventory.json, в той же папке):
    ///   Application.persistentDataPath / car_assembly_&lt;сцена&gt;__&lt;станция&gt;.json
    ///
    /// ПОЧЕМУ ФАЙЛ ТЕПЕРЬ НЕ ОДИН НА ПРОЕКТ:
    /// раньше состояние лежало в общем car_assembly.json, и машина, собранная
    /// в одной сцене, считалась собранной в ЛЮБОЙ другой сцене - новая
    /// пустая сцена открывалась "уже собранной" (жалоба пользователя).
    /// Теперь у каждой станции сборки свой файл: в ключ входит и имя сцены,
    /// и идентификатор станции. Новая сцена со стендом начинает с нуля,
    /// а старая сцена со собранной машиной остаётся собранной.
    ///
    /// ОБРАТНАЯ СОВМЕСТИМОСТЬ:
    /// старый общий файл car_assembly.json (версия 1) не удаляется и не
    /// портится. Станция, у которой включён флаг useLegacySaveAsFallback,
    /// при отсутствии своего файла читает старый общий файл и переносит его
    /// состояние в свой собственный файл (миграция). Все новые станции
    /// начинают с нуля - флаг у них снят.
    /// </summary>
    public static class CarAssemblySaveSystem
    {
        /// <summary>Актуальная версия формата файла.</summary>
        public const int SaveVersion = 2;

        /// <summary>
        /// Имя СТАРОГО общего файла сохранения (версия 1, один на проект).
        /// Оставлено для обратной совместимости: файл не удаляется, а
        /// используется как источник для миграции.
        /// </summary>
        public const string LegacyFileName = "car_assembly.json";

        /// <summary>Префикс имени файла сохранения станции.</summary>
        public const string FileNamePrefix = "car_assembly_";

        /// <summary>Расширение имени файла сохранения станции.</summary>
        public const string FileNameSuffix = ".json";

        /// <summary>
        /// Полный путь к СТАРОМУ общему файлу (для справки и миграции).
        /// Ровно та же папка, что и у PlayerInventory.SavePath.
        /// </summary>
        public static string LegacySavePath => Path.Combine(Application.persistentDataPath, LegacyFileName);

        /// <summary>
        /// Путь к старому общему файлу (историческое имя, оставлено
        /// для совместимости с внешним кодом и отчётами).
        /// </summary>
        public static string SavePath => LegacySavePath;

        /// <summary>
        /// Ключ станции: имя сцены + идентификатор станции.
        ///
        /// Имя сцены входит в ключ, потому что одна и та же станция
        /// (например, стенд) в разных сценах - это разные рабочие места
        /// со своим состоянием.
        /// </summary>
        public static string BuildStationKey(string sceneName, string stationId)
        {
            string scene = Sanitize(sceneName);
            string id = Sanitize(stationId);

            if (string.IsNullOrEmpty(scene)) scene = "NoScene";
            if (string.IsNullOrEmpty(id)) id = "station";

            return scene + "__" + id;
        }

        /// <summary>
        /// Полный путь к файлу сохранения конкретной станции.
        /// </summary>
        public static string SavePathFor(string stationKey)
        {
            string key = string.IsNullOrEmpty(stationKey) ? "station" : Sanitize(stationKey);
            return Path.Combine(Application.persistentDataPath, FileNamePrefix + key + FileNameSuffix);
        }

        /// <summary>
        /// Записать состояние сборки в файл конкретной станции.
        /// </summary>
        public static bool Save(CarAssemblySaveFile file, string stationKey)
        {
            if (file == null) return false;

            try
            {
                file.version = SaveVersion;
                string json = JsonUtility.ToJson(file, true);
                File.WriteAllText(SavePathFor(stationKey), json);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CarAssembly] Не удалось сохранить состояние сборки: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// Прочитать состояние сборки станции.
        ///
        /// Сначала ищется собственный файл станции. Если его нет и разрешён
        /// fallback на старое общее сохранение - читается старый файл, и
        /// loadedFromLegacy = true (вызывающая сторона должна перенести это
        /// состояние в собственный файл станции).
        ///
        /// Возвращает null, если файла нет или он не читается.
        /// </summary>
        public static CarAssemblySaveFile Load(string stationKey, bool allowLegacyFallback,
            out bool loadedFromLegacy)
        {
            loadedFromLegacy = false;

            try
            {
                string ownPath = SavePathFor(stationKey);
                if (File.Exists(ownPath))
                {
                    CarAssemblySaveFile own = ReadFile(ownPath);
                    if (own != null) return own;
                }

                if (!allowLegacyFallback) return null;
                if (!File.Exists(LegacySavePath)) return null;

                CarAssemblySaveFile legacy = ReadFile(LegacySavePath);
                if (legacy == null) return null;

                loadedFromLegacy = true;
                return legacy;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CarAssembly] Не удалось загрузить состояние сборки: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Есть ли файл сохранения у станции (без учёта старого общего файла).
        /// </summary>
        public static bool HasSave(string stationKey)
        {
            try
            {
                return File.Exists(SavePathFor(stationKey));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Удалить файл сохранения конкретной станции.
        /// Старый общий файл при этом НЕ трогается: он может пригодиться
        /// другой сцене, а своё состояние станция записывает заново.
        /// </summary>
        public static void Delete(string stationKey)
        {
            try
            {
                string path = SavePathFor(stationKey);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CarAssembly] Не удалось удалить файл сохранения сборки: " + e.Message);
            }
        }

        /// <summary>
        /// Прочитать файл сохранения (без разбора "свой/старый").
        /// </summary>
        private static CarAssemblySaveFile ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;

                string json = File.ReadAllText(path);
                if (string.IsNullOrEmpty(json)) return null;

                CarAssemblySaveFile file = JsonUtility.FromJson<CarAssemblySaveFile>(json);
                if (file == null) return null;

                // старый формат без списка сокетов - не ломаемся
                if (file.sockets == null) file.sockets = new List<CarAssemblySocketSaveEntry>();

                return file;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CarAssembly] Не удалось прочитать файл сохранения " + path + ": " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Убрать из строки символы, которые нельзя использовать в имени файла.
        /// </summary>
        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool allowed = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                               (c >= '0' && c <= '9') || c == '_' || c == '-';

                sb.Append(allowed ? c : '_');
            }

            return sb.ToString();
        }
    }
}
