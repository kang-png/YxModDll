using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;

namespace YxModDll.Mod
{

    [System.Serializable]
    public class AiBotData
    {
        public string name;
        public string api;
        public Dictionary<string, string> paramsDict;

        public AiBotData(string name, string api, Dictionary<string, string> paramsDict)
        {
            this.name = name;
            this.api = api;
            this.paramsDict = paramsDict;
        }
    }

    public class AiBot : MonoBehaviour
    {
        [Header("AI Bot配置")]
        public List<AiBotData> aiBots = new List<AiBotData>();

        private AiBotData currentAiBot;
        private int currentBotIndex = -1;

        public UnityAction<string> onResponseReceived;
        public UnityAction<string> onError;
        public UnityAction<string> onBotSwitched;

        void Awake()
        {
            InitializeAiBots();
        }

        void InitializeAiBots()
        {
            aiBots.Clear();

            aiBots.Add(new AiBotData("爱情公寓语录", "https://v2.xxapi.cn/api/aiqinggongyu", null));

            aiBots.Add(new AiBotData("毒鸡汤", "https://v2.xxapi.cn/api/dujitang", null));

            aiBots.Add(new AiBotData("舔狗日记", "https://v2.xxapi.cn/api/dog", null));

            var yiyanParams = new Dictionary<string, string>();
            yiyanParams.Add("type", "hitokoto");
            aiBots.Add(new AiBotData("随机一言古诗词", "https://v2.xxapi.cn/api/yiyan", yiyanParams));

            var turingParams = new Dictionary<string, string>();
            turingParams.Add("msg", "");
            aiBots.Add(new AiBotData("图灵", "https://v2.xxapi.cn/api/turing", turingParams));

            var qingyunkeParams = new Dictionary<string, string>();
            qingyunkeParams.Add("msg", "");
            qingyunkeParams.Add("key", "free");
            aiBots.Add(new AiBotData("青云客", "http://api.qingyunke.com/api.php", qingyunkeParams));
        }

        public bool SwitchAiBot(string botName)
        {
            for (int i = 0; i < aiBots.Count; i++)
            {
                if (aiBots[i].name == botName)
                {
                    return SwitchAiBot(i);
                }
            }

            string errorMsg = $"未找到名为 {botName} 的AI Bot";
            Debug.LogError(errorMsg);
            onError?.Invoke(errorMsg);
            return false;
        }

        public bool SwitchAiBot(int index)
        {
            if (index < 0 || index >= aiBots.Count)
            {
                string errorMsg = $"索引 {index} 超出范围 (0-{aiBots.Count - 1})";
                Debug.LogError(errorMsg);
                onError?.Invoke(errorMsg);
                return false;
            }

            currentBotIndex = index;
            currentAiBot = aiBots[index];

            string successMsg = $"已切换到：{currentAiBot.name}";
            Debug.Log(successMsg);
            onBotSwitched?.Invoke(currentAiBot.name);

            return true;
        }


        public AiBotData GetCurrentAiBot()
        {
            return currentAiBot;
        }


        public string GetCurrentBotName()
        {
            return currentAiBot?.name ?? "未选择";
        }

        public List<string> GetAllBotNames()
        {
            List<string> names = new List<string>();
            foreach (var bot in aiBots)
            {
                names.Add(bot.name);
            }
            return names;
        }


        public void SendRequest()
        {
            SendRequest("");
        }


        public void SendRequest(string userMessage)
        {
            if (currentAiBot == null)
            {
                string errorMsg = "未选择任何AI Bot，请先调用SwitchAiBot切换";
                Debug.LogError(errorMsg);
                onError?.Invoke(errorMsg);
                return;
            }

            StartCoroutine(SendRequestCoroutine(userMessage));
        }

        IEnumerator SendRequestCoroutine(string userMessage)
        {
            string url = BuildRequestUrl(userMessage);
            Debug.Log($"请求URL：{url}");

            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 15;

                yield return request.SendWebRequest();

#if UNITY_2020_1_OR_NEWER
            if (request.result == UnityWebRequest.Result.Success)
#else
                if (!request.isNetworkError && !request.isHttpError)
#endif
                {
                    string response = request.downloadHandler.text;
                    ProcessResponse(response);
                }
                else
                {
                    string errorMsg = GetErrorMessage(request);
                    Debug.LogError(errorMsg);
                    onError?.Invoke(errorMsg);
                }
            }
        }

        string GetErrorMessage(UnityWebRequest request)
        {
#if UNITY_2020_1_OR_NEWER
        return $"请求失败：{request.error} (Result: {request.result})";
#else
            string error = "";
            if (request.isNetworkError)
                error = "网络错误";
            if (request.isHttpError)
                error = "HTTP错误";
            return $"请求失败：{error} - {request.error}";
#endif
        }

        string BuildRequestUrl(string userMessage)
        {
            if (currentAiBot.paramsDict == null || currentAiBot.paramsDict.Count == 0)
            {
                return currentAiBot.api;
            }

            List<string> queryParams = new List<string>();

            foreach (var param in currentAiBot.paramsDict)
            {
                string value = param.Value;

                if (param.Key == "msg")
                {
                    if (!string.IsNullOrEmpty(userMessage))
                    {
                        value = UnityWebRequest.EscapeURL(userMessage);
                    }
                    else
                    {
                        value = UnityWebRequest.EscapeURL("你好");
                    }
                }
                else if (!string.IsNullOrEmpty(value))
                {
                    value = UnityWebRequest.EscapeURL(value);
                }

                queryParams.Add($"{param.Key}={value}");
            }

            string queryString = string.Join("&", queryParams);
            return $"{currentAiBot.api}?{queryString}";
        }

        void ProcessResponse(string rawResponse)
        {
            Debug.Log($"API返回：{rawResponse}");

            string displayText = "";

            try
            {
                if (currentAiBot.name == "青云客")
                {
                    var response = JsonUtility.FromJson<QingyunkeResponse>(rawResponse);
                    if (response != null && response.result == 0)
                    {
                        displayText = response.content;
                        onResponseReceived?.Invoke(displayText);
                    }
                    else
                    {
                        onError?.Invoke("青云客返回数据异常");
                    }
                }
                else
                {
                    var response = JsonUtility.FromJson<CommonApiResponse>(rawResponse);
                    if (response != null && response.code == 200)
                    {
                        displayText = response.data;
                        onResponseReceived?.Invoke(displayText);
                    }
                    else
                    {
                        onError?.Invoke($"API返回错误：{response?.msg ?? "未知错误"}");
                    }
                }
            }
            catch (Exception e)
            {
                string errorMsg = $"解析响应失败：{e.Message}\n原始数据：{rawResponse}";
                Debug.LogError(errorMsg);
                onError?.Invoke(errorMsg);
            }
        }

        [System.Serializable]
        private class CommonApiResponse
        {
            public int code;
            public string msg;
            public string data;
            public string request_id;
        }

        [System.Serializable]
        private class QingyunkeResponse
        {
            public int result;
            public string content;
        }

    }
}
