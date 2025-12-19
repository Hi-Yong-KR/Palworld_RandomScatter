using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace UAssetCombiRankRandomizer
{
    class Program
    {
        static void Main(string[] args)
        {
            string inputPath = "DT_PalMonsterParameter_Common.uasset";
            string outputPath = "DT_PalMonsterParameter_Common_mod.uasset";
            string usmappath = @"Mappings.usmap";
            Usmap mappings = null;

            try
            {
                mappings = new Usmap();
                mappings.SkipBlueprintSchemas = true;
                mappings.Read(mappings.PathToReader(usmappath));

                var asset = new UAsset(inputPath, EngineVersion.VER_UE5_1, mappings);

                var rowOrder = new List<string>();
                var combiRanks = new List<int>();

                var rowMap = new Dictionary<string, StructPropertyData>(StringComparer.OrdinalIgnoreCase);
                var ignoreSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var rowProperties = new Dictionary<string, RowProperties>(StringComparer.OrdinalIgnoreCase);

                foreach (var export in asset.Exports)
                {
                    if (export is DataTableExport dataTable)
                    {
                        foreach (var structData in dataTable.Table.Data)
                        {
                            string rowName = structData.Name.ToString();
                            int? combiRank = null;
                            int? rarity = null;
                            string ignoreCombi = null;

                            foreach (var prop in structData.Value)
                            {
                                if (prop is IntPropertyData intProp)
                                {
                                    if (prop.Name.ToString() == "CombiRank")
                                        combiRank = intProp.Value;
                                    else if (prop.Name.ToString() == "Rarity")
                                        rarity = intProp.Value;
                                }
                                else if (prop is StrPropertyData strProp && prop.Name.ToString() == "IgnoreCombi")
                                {
                                    ignoreCombi = strProp.Value?.ToString()?.Trim();
                                }
                            }

                            rowMap[rowName] = structData;
                            rowProperties[rowName] = new RowProperties
                            {
                                CombiRank = combiRank,
                                Rarity = rarity,
                                IgnoreCombi = ignoreCombi
                            };

                            bool startsWithBossOrRaid = rowName.StartsWith("boss", StringComparison.OrdinalIgnoreCase) ||
                                                        rowName.StartsWith("raid", StringComparison.OrdinalIgnoreCase);

                            bool shouldIgnore =
                                combiRank == 0 ||
                                combiRank == 1 ||
                                combiRank == 9 ||
                                combiRank == 90 ||
                                combiRank == 9999 ||
                                rarity == 20 ||
                                string.Equals(ignoreCombi, "True", StringComparison.OrdinalIgnoreCase) ||
                                startsWithBossOrRaid;

                            if (shouldIgnore)
                            {
                                ignoreSet.Add(rowName);
                            }
                            else if (combiRank.HasValue)
                            {
                                rowOrder.Add(rowName);
                                combiRanks.Add(combiRank.Value);
                            }
                        }
                    }
                }

                // 셔플
                Random rand = new Random();
                for (int i = combiRanks.Count - 1; i > 0; i--)
                {
                    int j = rand.Next(i + 1);
                    (combiRanks[i], combiRanks[j]) = (combiRanks[j], combiRanks[i]);
                }

                int shuffleIndex = 0;
                foreach (var rowName in rowMap.Keys)
                {
                    var structData = rowMap[rowName];

                    for (int i = 0; i < structData.Value.Count; i++)
                    {
                        if (structData.Value[i] is IntPropertyData intProp && intProp.Name.ToString() == "CombiRank")
                        {
                            if (ignoreSet.Contains(rowName))
                            {
                                Console.WriteLine($"{rowName}: 제외됨 (조건에 의해 셔플 제외)");
                            }
                            else
                            {
                                int newRank = combiRanks[shuffleIndex++];
                                intProp.Value = newRank;
                                Console.WriteLine($"{rowName}: CombiRank -> {newRank}");

                                SyncCombiRankIfAllowed("BOSS_" + rowName, newRank, rowMap, rowProperties);
                                SyncCombiRankIfAllowed("RAID_" + rowName, newRank, rowMap, rowProperties);
                            }
                            break;
                        }
                    }
                }

                asset.Write(outputPath);

                // 저장 확인 로그
                Console.WriteLine($"\n✔ 저장 완료: {outputPath}");
                Console.WriteLine($"파일 크기: {new FileInfo(outputPath).Length} 바이트");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"오류 발생: {ex.Message}");
                Exception inner = ex.InnerException;
                while (inner != null)
                {
                    Console.WriteLine($"InnerException: {inner.Message}");
                    inner = inner.InnerException;
                }
            }

            Console.WriteLine("\n작업이 완료되었습니다. 아무 키나 눌러 종료하세요.");
            Console.ReadKey();
        }

        static void SyncCombiRankIfAllowed(string rowName, int newRank,
            Dictionary<string, StructPropertyData> rowMap,
            Dictionary<string, RowProperties> rowProperties)
        {
            if (rowMap.TryGetValue(rowName, out var structData) &&
                rowProperties.TryGetValue(rowName, out var props))
            {
                bool shouldIgnore =
                    props.CombiRank == 0 ||
                    props.CombiRank == 1 ||
                    props.CombiRank == 9 ||
                    props.CombiRank == 90 ||
                    props.CombiRank == 9999 ||
                    props.Rarity == 20 ||
                    string.Equals(props.IgnoreCombi, "True", StringComparison.OrdinalIgnoreCase);

                if (shouldIgnore)
                {
                    Console.WriteLine($"{rowName}: 동기화 제외 (조건에 의해)");
                    return;
                }

                for (int i = 0; i < structData.Value.Count; i++)
                {
                    if (structData.Value[i] is IntPropertyData intProp && intProp.Name.ToString() == "CombiRank")
                    {
                        intProp.Value = newRank;
                        Console.WriteLine($"{rowName}: CombiRank 동기화 -> {newRank}");
                        break;
                    }
                }
            }
        }

        class RowProperties
        {
            public int? CombiRank { get; set; }
            public int? Rarity { get; set; }
            public string IgnoreCombi { get; set; }
        }
    }
}
