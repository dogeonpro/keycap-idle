#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.Build;

/// <summary>
/// 어린이 게임이라 광고 부품이 저절로 넣는 "광고 번호·맞춤형 광고" 권한을 앱에서 빼요. 지우면 안 돼요!
/// (구글 플레이 가족 정책: 어린이의 광고 번호를 보내면 안 됨)
/// </summary>
public class ChildAdManifest : IPostGenerateGradleAndroidProject
{
    static readonly string[] Remove =
    {
        "com.google.android.gms.permission.AD_ID",
        "android.permission.ACCESS_ADSERVICES_AD_ID",
        "android.permission.ACCESS_ADSERVICES_ATTRIBUTION",
        "android.permission.ACCESS_ADSERVICES_TOPICS",
    };

    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        // 가장 힘이 센 launcher 쪽에 적어야 다른 부품이 넣은 것까지 빠져요
        string file = Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml");
        if (!File.Exists(file)) throw new BuildFailedException("ChildAdManifest: launcher AndroidManifest.xml 을 못 찾았어요: " + file);
        XNamespace a = "http://schemas.android.com/apk/res/android", tools = "http://schemas.android.com/tools";
        var doc = XDocument.Load(file);
        var root = doc.Root;
        root.SetAttributeValue(XNamespace.Xmlns + "tools", tools.NamespaceName);
        foreach (string p in Remove)
        {
            root.Elements("uses-permission").Where(e => (string)e.Attribute(a + "name") == p).Remove();
            root.Add(new XElement("uses-permission", new XAttribute(a + "name", p), new XAttribute(tools + "node", "remove")));
        }
        doc.Save(file);
    }
}
#endif
