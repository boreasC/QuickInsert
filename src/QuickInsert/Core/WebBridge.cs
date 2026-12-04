using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using QuickInsert.Models;

namespace QuickInsert.Core
{
    public sealed class BridgeInitState
    {
        public AppConfig Config { get; set; }
        public bool FastInsertEnabled { get; set; }
        public bool IsEditingPaused { get; set; }
        public string ConfigFilePath { get; set; }
        public string Theme { get; set; }
    }

    public sealed class BridgeImportResult
    {
        public bool Cancelled { get; set; }
        public AppConfig Config { get; set; }
    }

    public sealed class BridgeExportResult
    {
        public bool Cancelled { get; set; }
        public string FileName { get; set; }
        public string Message { get; set; }
    }

    public sealed class BridgeDemoResult
    {
        public AppConfig Config { get; set; }
        public PresetGroup DemoPreset { get; set; }
    }

    /// <summary>
    /// 宿主侧回调接口，将 WebBridge 协议解析与 WinForms/WebView2 具体实现解耦，便于单元测试。
    /// </summary>
    public interface IWebBridgeHost
    {
        BridgeInitState GetInitialState();
        void OnFrontendReady(string theme);
        bool SetFastInsertEnabled(bool enabled);
        bool ToggleFastInsert();
        AppConfig SaveConfig(AppConfig config);
        string SetTheme(string theme);
        AppConfig SetLaunchAtStartup(bool enabled);
        BridgeDemoResult LoadDemoPreset();
        BridgeImportResult ImportConfig();
        BridgeExportResult ExportConfig(AppConfig config);
        string OpenConfigFolder();
        void SaveFloatPosition(int x, int y);
    }

    [DataContract]
    internal sealed class BridgeRequestEnvelope
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "type")]
        public string Type { get; set; }

        [DataMember(Name = "payload")]
        public BridgeRequestPayload Payload { get; set; }
    }

    [DataContract]
    internal sealed class BridgeRequestPayload
    {
        [DataMember(Name = "enabled")]
        public bool? Enabled { get; set; }

        [DataMember(Name = "active")]
        public bool? Active { get; set; }

        [DataMember(Name = "config")]
        public AppConfig Config { get; set; }

        [DataMember(Name = "theme")]
        public string Theme { get; set; }

        [DataMember(Name = "x")]
        public int? X { get; set; }

        [DataMember(Name = "y")]
        public int? Y { get; set; }
    }

    [DataContract]
    internal sealed class BridgeResponseEnvelope
    {
        [DataMember(Name = "id", EmitDefaultValue = false)]
        public string Id { get; set; }

        [DataMember(Name = "ok")]
        public bool Ok { get; set; }

        [DataMember(Name = "data", EmitDefaultValue = false)]
        public BridgeResponseData Data { get; set; }

        [DataMember(Name = "error", EmitDefaultValue = false)]
        public string Error { get; set; }
    }

    [DataContract]
    internal sealed class BridgeResponseData
    {
        [DataMember(Name = "config", EmitDefaultValue = false)]
        public AppConfig Config { get; set; }

        [DataMember(Name = "demoPreset", EmitDefaultValue = false)]
        public PresetGroup DemoPreset { get; set; }

        [DataMember(Name = "fastInsertEnabled", EmitDefaultValue = false)]
        public bool? FastInsertEnabled { get; set; }

        [DataMember(Name = "isEditingPaused", EmitDefaultValue = false)]
        public bool? IsEditingPaused { get; set; }

        [DataMember(Name = "configFilePath", EmitDefaultValue = false)]
        public string ConfigFilePath { get; set; }

        [DataMember(Name = "runtime", EmitDefaultValue = false)]
        public string Runtime { get; set; }

        [DataMember(Name = "theme", EmitDefaultValue = false)]
        public string Theme { get; set; }

        [DataMember(Name = "launchAtStartup", EmitDefaultValue = false)]
        public bool? LaunchAtStartup { get; set; }

        [DataMember(Name = "cancelled", EmitDefaultValue = false)]
        public bool? Cancelled { get; set; }

        [DataMember(Name = "fileName", EmitDefaultValue = false)]
        public string FileName { get; set; }

        [DataMember(Name = "message", EmitDefaultValue = false)]
        public string Message { get; set; }

        [DataMember(Name = "ready", EmitDefaultValue = false)]
        public bool? Ready { get; set; }
    }

    [DataContract]
    internal sealed class BridgeEventEnvelope
    {
        [DataMember(Name = "event")]
        public string EventName { get; set; }

        [DataMember(Name = "payload")]
        public BridgeEventPayload Payload { get; set; }
    }

    [DataContract]
    internal sealed class BridgeEventPayload
    {
        [DataMember(Name = "fastInsertEnabled", EmitDefaultValue = false)]
        public bool? FastInsertEnabled { get; set; }

        [DataMember(Name = "isEditingPaused", EmitDefaultValue = false)]
        public bool? IsEditingPaused { get; set; }

        [DataMember(Name = "config", EmitDefaultValue = false)]
        public AppConfig Config { get; set; }

        [DataMember(Name = "theme", EmitDefaultValue = false)]
        public string Theme { get; set; }

        [DataMember(Name = "notice", EmitDefaultValue = false)]
        public string Notice { get; set; }
    }

    /// <summary>
    /// 前端 WebView2 与 C# 原生宿主之间的双向 JSON 协议路由器（零第三方依赖）。
    /// </summary>
    public sealed class WebBridge
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private readonly IWebBridgeHost _host;

        public WebBridge(IWebBridgeHost host)
        {
            if (host == null)
            {
                throw new ArgumentNullException("host");
            }
            _host = host;
        }

        public static string NormalizeTheme(string theme)
        {
            if (!string.IsNullOrWhiteSpace(theme) &&
                string.Equals(theme.Trim(), "dark", StringComparison.OrdinalIgnoreCase))
            {
                return "dark";
            }
            return "light";
        }

        /// <summary>
        /// 处理一条来自前端的 JSON 请求消息，返回序列化后的 JSON 响应字符串。
        /// </summary>
        public string HandleRequestJson(string requestJson)
        {
            BridgeRequestEnvelope req = null;
            try
            {
                req = Deserialize<BridgeRequestEnvelope>(requestJson);
            }
            catch (Exception ex)
            {
                return Serialize(new BridgeResponseEnvelope
                {
                    Ok = false,
                    Error = "无法解析前端消息：" + ex.Message
                });
            }

            if (req == null || string.IsNullOrWhiteSpace(req.Type))
            {
                return Serialize(new BridgeResponseEnvelope
                {
                    Id = req != null ? req.Id : null,
                    Ok = false,
                    Error = "消息缺少有效的 type 字段。"
                });
            }

            string action = req.Type.Trim();
            BridgeRequestPayload payload = req.Payload ?? new BridgeRequestPayload();

            try
            {
                BridgeResponseData data = Dispatch(action, payload);
                return Serialize(new BridgeResponseEnvelope
                {
                    Id = req.Id,
                    Ok = true,
                    Data = data
                });
            }
            catch (Exception ex)
            {
                return Serialize(new BridgeResponseEnvelope
                {
                    Id = req.Id,
                    Ok = false,
                    Error = ex.Message
                });
            }
        }

        /// <summary>
        /// 构造宿主主动推送给前端的 state:changed 事件 JSON。
        /// </summary>
        public static string SerializeStateChangedEvent(
            bool? fastInsertEnabled,
            bool? isEditingPaused,
            AppConfig config,
            string notice = null,
            string theme = null)
        {
            return Serialize(new BridgeEventEnvelope
            {
                EventName = "state:changed",
                Payload = new BridgeEventPayload
                {
                    FastInsertEnabled = fastInsertEnabled,
                    IsEditingPaused = isEditingPaused,
                    Config = config,
                    Theme = theme,
                    Notice = notice
                }
            });
        }

        private BridgeResponseData Dispatch(string action, BridgeRequestPayload payload)
        {
            switch (action)
            {
                case "app:init":
                case "getState":
                {
                    BridgeInitState init = _host.GetInitialState();
                    return new BridgeResponseData
                    {
                        Config = init.Config,
                        FastInsertEnabled = init.FastInsertEnabled,
                        IsEditingPaused = init.IsEditingPaused,
                        ConfigFilePath = init.ConfigFilePath,
                        Theme = NormalizeTheme(init.Theme),
                        Runtime = "webview2"
                    };
                }

                case "app:ready":
                case "ready":
                {
                    string normalizedTheme = NormalizeTheme(payload.Theme);
                    _host.OnFrontendReady(normalizedTheme);
                    BridgeInitState init = _host.GetInitialState();
                    return new BridgeResponseData
                    {
                        Ready = true,
                        Theme = normalizedTheme,
                        FastInsertEnabled = init.FastInsertEnabled,
                        IsEditingPaused = init.IsEditingPaused
                    };
                }

                case "hook:setEnabled":
                case "setActive":
                {
                    bool desired = payload.Enabled ?? payload.Active ?? false;
                    bool actual = _host.SetFastInsertEnabled(desired);
                    return new BridgeResponseData
                    {
                        FastInsertEnabled = actual
                    };
                }

                case "toggleActive":
                {
                    bool actual = _host.ToggleFastInsert();
                    return new BridgeResponseData
                    {
                        FastInsertEnabled = actual
                    };
                }

                case "config:save":
                case "saveConfig":
                {
                    if (payload.Config == null)
                    {
                        throw new ArgumentException("缺少 config 参数。");
                    }
                    AppConfig saved = _host.SaveConfig(payload.Config);
                    return new BridgeResponseData
                    {
                        Config = saved
                    };
                }

                case "ui:setTheme":
                case "setTheme":
                {
                    string applied = _host.SetTheme(NormalizeTheme(payload.Theme));
                    return new BridgeResponseData
                    {
                        Theme = NormalizeTheme(applied)
                    };
                }

                case "startup:setEnabled":
                {
                    bool desired = payload.Enabled ?? false;
                    AppConfig saved = _host.SetLaunchAtStartup(desired);
                    return new BridgeResponseData
                    {
                        Config = saved,
                        LaunchAtStartup = saved.LaunchAtStartup
                    };
                }

                case "config:loadDemo":
                case "loadDemoPreset":
                {
                    BridgeDemoResult demo = _host.LoadDemoPreset();
                    return new BridgeResponseData
                    {
                        Config = demo.Config,
                        DemoPreset = demo.DemoPreset
                    };
                }

                case "config:import":
                case "importConfig":
                {
                    BridgeImportResult imported = _host.ImportConfig();
                    return new BridgeResponseData
                    {
                        Cancelled = imported.Cancelled,
                        Config = imported.Config
                    };
                }

                case "config:export":
                case "exportConfig":
                {
                    BridgeExportResult exported = _host.ExportConfig(payload.Config);
                    return new BridgeResponseData
                    {
                        Cancelled = exported.Cancelled,
                        FileName = exported.FileName,
                        Message = exported.Message
                    };
                }

                case "config:openFolder":
                case "openConfigDir":
                {
                    string message = _host.OpenConfigFolder();
                    return new BridgeResponseData
                    {
                        Message = message
                    };
                }

                case "float:savePosition":
                {
                    if (payload.X.HasValue && payload.Y.HasValue)
                    {
                        _host.SaveFloatPosition(payload.X.Value, payload.Y.Value);
                    }
                    return new BridgeResponseData();
                }

                default:
                    throw new NotSupportedException("不支持的 Bridge 操作类型：" + action);
            }
        }

        private static string Serialize<T>(T value)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream ms = new MemoryStream())
            {
                serializer.WriteObject(ms, value);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        private static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default(T);
            }
            byte[] bytes = Utf8NoBom.GetBytes(json);
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                return (T)serializer.ReadObject(ms);
            }
        }
    }
}
