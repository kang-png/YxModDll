using UnityEngine;
using Multiplayer;
using HumanAPI;
using System;
using I2.Loc;

namespace YxModDll.Mod
{
    public class FPSCounter : MonoBehaviour
    {
        private float elapsedTime;
        private int frameCount;
        private int fps;
        private float latency;

        public static bool showFPS;

        public string levelTitle = "加载中...";

        private GUIStyle style;
        private readonly GUIContent fpsLabel = new GUIContent("帧数: 0 FPS");
        private readonly GUIContent latencyLabel = new GUIContent("延迟: 0 ms");
        private readonly GUIContent clockLabel = new GUIContent();
        private readonly GUIContent levelLabel = new GUIContent();
        private readonly GUIContent progressLabel = new GUIContent();
        private long clockSecond = -1;
        private int checkpoint = -1, checkpointCount = -1;

        private void Awake() { useGUILayout = false; }


        private void GetlevelTitle()
        {
            if (App.state == AppSate.ServerPlayLevel || App.state == AppSate.ClientPlayLevel)
            {
                if (levelTitle == "加载中...")
                {
                    if (Game.instance.workshopLevel != null)
                    {
                        levelTitle = Game.instance.workshopLevel.title;
                        return;
                    }

                    string path;
                    switch (Game.instance.currentLevelType)
                    {
                        case WorkshopItemSource.BuiltIn:
                            WorkshopRepository.instance.LoadBuiltinLevels();
                            path = "builtin:" + Game.instance.currentLevelNumber;//  LevelID
                            break;
                        case WorkshopItemSource.EditorPick:
                            WorkshopRepository.instance.LoadEditorPickLevels();
                            path = "editorpick:" + Game.instance.currentLevelNumber; //dispInfo.LevelID;
                            break;
                        default:
                            path = "ws:" + Game.instance.currentLevelNumber; //dispInfo.LevelID + "/";
                            break;
                    }
                    WorkshopLevelMetadata item = WorkshopRepository.instance.levelRepo.GetItem(path);
                    if (item != null)
                    {
                        levelTitle = item.title;
                        //LevelImage.texture = item.thumbnailTexture;
                        //LevelImage.enabled = LevelImage.texture != null;
                    }
                    else if (Game.instance.currentLevelNumber == (Game.instance.levels.Length - 1))
                    {
                        levelTitle = ScriptLocalization.Get("LEVEL/" + Game.instance.levels[Game.instance.levels.Length - 1]);
                        //LevelImage.texture = HFFResources.instance.FindTextureResource("LevelImages/" + Game.instance.levels[Game.instance.levels.Length - 1]);
                        //LevelImage.enabled = true;
                    }
                }
            }
            else
            {
                levelTitle = "加载中...";
            }
        }

        void Update()
        {
            if (!showFPS) return;


            elapsedTime += Time.unscaledDeltaTime;
            frameCount++;

            if (elapsedTime >= 0.5f)
            {
                fps = Mathf.RoundToInt(frameCount / elapsedTime);
                elapsedTime = 0f;
                frameCount = 0;

                latency = NetGame.instance?.clientLatency?.latency ?? 0;

                GetlevelTitle();
                fpsLabel.text = $"帧数: {fps} FPS";
                latencyLabel.text = $"延迟: {latency:F0} ms";
                levelLabel.text = $"图名: {levelTitle}";

                //if (Game.instance.workshopLevel == null)
                //{

                //        List<string> list = TutorialRepository.instance.ListShownItems(Game.instance.currentLevelNumber, Game.instance.currentCheckpointNumber + 1);
                //        while (list.Count > 5)
                //        {
                //            list.RemoveAt(0);
                //        }
                //    levelTitle = string.Join("\r\n-----\r\n", list.ToArray());

                //}
                //else
                //{
                //    levelTitle = Game.instance.workshopLevel.title;
                //}



                //// 每帧尝试绑定一次 LevelText，如果还没找到
                //if (LevelTextRef == null)
                //{
                //    var infoBox = GameObject.FindObjectOfType<LevelInformationBox>();
                //    if (infoBox != null)
                //    {
                //        LevelTextRef = infoBox.LevelText;
                //    }
                //}

                //// 读取标题
                //if (LevelTextRef != null)
                //{
                //    levelTitle = LevelTextRef.text;
                //}
            }
            DateTime now = DateTime.Now;
            long second = now.Ticks / TimeSpan.TicksPerSecond;
            if (clockSecond != second)
            {
                clockSecond = second;
                clockLabel.text = $"时间: {now:HH:mm:ss}";
            }
            if (Game.instance != null && Game.currentLevel != null && Game.currentLevel.checkpoints != null)
            {
                int total = Game.currentLevel.checkpoints.Length;
                int current = Mathf.Clamp(Game.instance.currentCheckpointNumber, 0, total - 1);
                if (checkpoint != current || checkpointCount != total)
                {
                    checkpoint = current; checkpointCount = total;
                    progressLabel.text = $"进度: {current + 1}/{total}";
                }
            }
            else { checkpoint = checkpointCount = -1; progressLabel.text = string.Empty; }
        }

        private void OnGUI()
        {
            if (!showFPS || FreeRoamCam.allowFreeRoam || MiniMap.IsWorldMapOpen) return;
            if (Event.current.type != EventType.Layout && Event.current.type != EventType.Repaint) return;
            using (UI.BeginGuiScale())
            {
                if (style == null)
                {
                    style = new GUIStyle
                    {
                        fontSize = 22,
                        normal = { textColor = Color.white }
                    };
                }
                const float lineHeight = 27.5f;
                GUI.Label(new Rect(10, 10, 500, lineHeight), fpsLabel, style);
                GUI.Label(new Rect(10, 10 + lineHeight, 500, lineHeight), latencyLabel, style);
                GUI.Label(new Rect(10, 10 + lineHeight * 2, 500, lineHeight), clockLabel, style);
                GUI.Label(new Rect(10, 10 + lineHeight * 3, 500, lineHeight), levelLabel, style);
                if (checkpointCount >= 0) GUI.Label(new Rect(10, 10 + lineHeight * 4, 500, lineHeight), progressLabel, style);
            }
        }
    }
}
