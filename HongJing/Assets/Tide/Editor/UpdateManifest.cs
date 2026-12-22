#if UNITY_ANDROID && TIDE_PUBLIC
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

namespace Tide.Editor
{
    // Website distribution only. Keep the generated Unity activity manifest.
    public sealed class UpdateManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder=>100;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file=Path.Combine(path,"src/main/AndroidManifest.xml");
            XNamespace android="http://schemas.android.com/apk/res/android";
            var doc=XDocument.Load(file);
            foreach(string permission in new[]{"android.permission.REQUEST_INSTALL_PACKAGES",
                                                "android.permission.UPDATE_PACKAGES_WITHOUT_USER_ACTION"})
                if(!doc.Root.Elements("uses-permission").Any(p=>(string)p.Attribute(android+"name")==permission))
                    doc.Root.AddFirst(new XElement("uses-permission",new XAttribute(android+"name",permission)));
            var app=doc.Root.Element("application");
            const string receiver="org.tideworks.community.GameUpdate";
            app.Elements("receiver").Where(r=>(string)r.Attribute(android+"name")==receiver).Remove();
            app.Add(new XElement("receiver",new XAttribute(android+"name",receiver),new XAttribute(android+"exported","false")));
#if TIDE_UPDATE_QA
            app.SetAttributeValue(android+"usesCleartextTraffic","true");
#endif
            doc.Save(file);
        }
    }
}
#endif
