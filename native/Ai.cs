// 이 컴퓨터의 Ollama. AI 가 하는 일은 셋뿐이다 — 클래스룸 공지 속 날짜 뽑기, 긴 글·캡처에서 할 일 찾기, 채팅 말 알아듣기.
// 셋 다 모델은 JSON 만 내고, 날짜 계산과 실제로 넣고 고치는 일은 앱이 한다.
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace Seorap;

public static class Ai
{
    public static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };
    static string Url => (Store.S("ollamaUrl") ?? "http://127.0.0.1:11434").TrimEnd('/');

    public static async Task<List<string>> Models()
    {
        try
        {
            using var cts = new CancellationTokenSource(2500);
            var s = await Http.GetStringAsync(Url + "/api/tags", cts.Token);
            return (JsonNode.Parse(s)?["models"] as JsonArray)?.Select(m => m?["name"]?.GetValue<string>()).Where(x => x != null).ToList() ?? new();
        }
        catch { return null; }   // null = Ollama 꺼짐
    }

    // 설정의 모델이 지워졌으면 깔려 있는 것으로 바꾼다.
    public static async Task<string> UseModel(string key)
    {
        var want = Store.S(key) ?? Store.S("model") ?? "qwen3.5:9b";
        var have = await Models();
        if (have == null) throw new Exception("Ollama 가 꺼져 있어요");
        if (have.Count == 0) throw new Exception("깔린 AI 모델이 없어요");
        if (have.Contains(want)) return want;
        var pick = have.FirstOrDefault(m => m.StartsWith("qwen")) ?? have[0];
        UI.Call(() => { Store.Settings[key] = pick; Store.SaveSettings(); return 0; });
        return pick;
    }

    static async Task<JsonNode> Post(string path, JsonObject body, int timeoutMs, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            using var res = await Http.PostAsync(Url + path, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), cts.Token);
            var text = await res.Content.ReadAsStringAsync(cts.Token);
            if (!res.IsSuccessStatusCode) throw new Exception("Ollama 오류 " + (int)res.StatusCode + ": " + text.Truncate(200));
            return JsonNode.Parse(text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new Exception("AI 가 너무 오래 걸려서 멈췄어요"); }
    }

    /* 공지에서 날짜 뽑기 — 생각 모드 + 도구 호출. 생각 모드에 JSON 스키마(format)를 같이 주면
       생각이 끝나지 않는다(275초, 빈 답). 날짜는 KoDate 가 다시 계산한다(Classroom.CheckDate). */
    public static async Task<List<JsonObject>> Extract(string text, DateOnly bas)
    {
        var model = await UseModel("extractModel");
        var tool = JsonNode.Parse("""
        [{"type":"function","function":{"name":"add_deadline","description":"챙겨야 할 날짜 하나를 적는다",
          "parameters":{"type":"object","properties":{
            "title":{"type":"string","description":"무엇을 해야 하는지 짧게. 날짜 표현은 빼고"},
            "phrase":{"type":"string","description":"공지 원문에서 그 날짜를 말한 부분을 글자 그대로"},
            "date":{"type":"string","description":"YYYY-MM-DD"}},"required":["title","phrase","date"]}}}]
        """);
        var sys = string.Join("\n",
            "너는 학교 공지에서 학생이 챙겨야 할 날짜를 찾아 add_deadline 도구로 하나씩 적는다.",
            "제출 마감, 준비물을 가져올 날, 시험 · 평가 · 발표 · 대회 날을 모두 따로 적는다.",
            "이 공지가 올라온 날은 " + D.Iso(bas) + " " + D.WdName(bas) + "요일이다. \"내일\", \"다음 주 수요일\" 같은 말은 이 날을 기준으로 계산한다.",
            "날짜가 정해진 일이 없으면 도구를 부르지 않는다. 날짜가 바뀌었으면 바뀐 날짜만 적는다.");
        var body = new JsonObject
        {
            ["model"] = model, ["stream"] = false, ["think"] = true, ["tools"] = tool, ["keep_alive"] = "30m",
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = 8192, ["num_predict"] = 2500 },
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = sys },
                new JsonObject { ["role"] = "user", ["content"] = text.Length > 3000 ? text[..3000] : text }),
        };
        var j = await Post("/api/chat", body, 150000);
        var outList = new List<JsonObject>();
        if (j?["message"]?["tool_calls"] is JsonArray calls)
            foreach (var c in calls)
            {
                var a = c?["function"]?["arguments"];
                if (a is JsonObject o) outList.Add(o);
                else if (a is JsonValue v && v.TryGetValue<string>(out var s)) try { if (JsonNode.Parse(s) is JsonObject p) outList.Add(p); } catch { }
            }
        return outList;
    }

    // ── 긴 글·캡처에서 할 일 찾기. when 은 적힌 말 그대로 받고 날짜는 앱이 계산한다 (Extract.cs) ──
    public static async Task<List<JsonObject>> Items(string text, byte[] image, CancellationToken ct)
    {
        var model = await UseModel("chatModel");
        const string sys = """
            너는 학교 공지와 단체 채팅에서 학생이 챙길 일을 빠짐없이 뽑아 JSON 으로만 낸다.
            items 의 각 칸:
            - title: 무엇을 하는지 짧게 (날짜와 시각은 빼고. 예: 물리 실험 보고서 제출)
            - kind: 과제(제출·시험·평가·발표·준비물처럼 해내야 하는 것) 또는 일정(행사·모임·방학식처럼 가기만 하면 되는 것)
            - when: 글에 적힌 날짜 표현을 글자 그대로 (예: 12월 29일(화) 23:59까지, 다음 주 수요일). 직접 계산하지 않는다. 날짜가 없으면 빈 글
            - subject: 과목 이름. 모르면 빈 글
            챙길 일이 없으면 items 를 비운다. 인사말, 잡담, 문의처, 이미 끝난 일은 넣지 않는다. 같은 일은 한 번만 넣는다.
            """;
        var msg = new JsonObject { ["role"] = "user", ["content"] = image == null ? text.Truncate(6000) : (string.IsNullOrWhiteSpace(text) ? "이 캡처 속 글에서 뽑아 줘." : text.Truncate(500)) };
        if (image != null) msg["images"] = new JsonArray(Convert.ToBase64String(image));
        var body = new JsonObject
        {
            ["model"] = model, ["stream"] = false, ["think"] = false, ["keep_alive"] = "30m",
            ["format"] = JsonNode.Parse("""{"type":"object","properties":{"items":{"type":"array","items":{"type":"object","properties":{"title":{"type":"string"},"kind":{"type":"string","enum":["과제","일정"]},"when":{"type":"string"},"subject":{"type":"string"}},"required":["title","kind","when","subject"]}}},"required":["items"]}"""),
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = 16384, ["num_predict"] = 1200 },
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = sys }, msg),
        };
        var j = await Post("/api/chat", body, 180000, ct);
        var c = j?["message"]?["content"]?.GetValue<string>() ?? "";
        try { return (JsonNode.Parse(c)?["items"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new(); } catch { return new(); }
    }

    // ── 채팅: 모델은 계획(JSON)만 낸다. 실행과 답 글은 ChatTools.Execute ──
    // history 는 지난 대화 (user = 사용자 말, assistant = 앱이 실제로 한 일을 적은 글).
    public static async Task<JsonObject> Plan(List<JsonObject> history, string system, CancellationToken ct)
    {
        var model = await UseModel("chatModel");
        var msgs = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system });
        foreach (var m in history.TakeLast(12)) msgs.Add(m.DeepClone());
        var body = new JsonObject
        {
            ["model"] = model, ["stream"] = false, ["think"] = false, ["keep_alive"] = "30m", ["format"] = ChatTools.Format(),
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = 16384, ["num_predict"] = 600 }, ["messages"] = msgs,
        };
        for (int tries = 0; ; tries++)
        {
            var j = await Post("/api/chat", body, 240000, ct);
            var content = j?["message"]?["content"]?.GetValue<string>() ?? "";
            try { if (JsonNode.Parse(content) is JsonObject o) return o; } catch { }
            if (tries >= 1) throw new Exception("AI 답을 읽지 못했어요");
        }
    }

    // 첫 말이 느리지 않게 모델을 미리 올려 둔다 (채팅 화면을 열 때)
    static DateTime warmed;
    public static async void Warm()
    {
        if ((DateTime.Now - warmed).TotalMinutes < 20) return;
        warmed = DateTime.Now;
        try { var m = await UseModel("chatModel"); await Post("/api/generate", new JsonObject { ["model"] = m, ["keep_alive"] = "30m", ["options"] = new JsonObject { ["num_ctx"] = 16384 } }, 60000); } catch { }
    }
}
