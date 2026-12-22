#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tide.Client
{
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    internal static partial class SessionVault
    {
        // Exercise the same DPAPI primitive with an ordinary public phrase.
        // No player token, profile, saved file or other process is accessed.
        public static bool CheckLocalBinding()
        {
            const string phrase="Tideworks memory-only check";
            const string first="http://127.0.0.1:58501", second="http://127.0.0.1:58502";
            var encrypted=Seal(Encoding.UTF8.GetBytes(phrase),first,true);
            if (encrypted==null || Encoding.UTF8.GetString(encrypted)==phrase) return false;
            var result=Seal((byte[])encrypted.Clone(),first,false);
            var different=Seal(encrypted,second,false);
            return result!=null && Encoding.UTF8.GetString(result)==phrase && different==null;
        }
    }
#endif

    public sealed partial class TideGame
    {
        IEnumerator PairAccountFields()
        {
            PairRequire(link.IsCheck && !link.HasToken && !link.Stored && !netRemember &&
                !netShowSaved && ScreenPage==Page.Login && netAuth==0,"isolated-no-saved-login");
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            PairRequire(SessionVault.CheckLocalBinding(),"windows-dpapi-memory-only-origin-binding");
#endif
            PairRequire(!ui.Base.GetComponentsInChildren<Button>().Any(b=>b.name=="Btn·恢复上次登录会话"),
                "no-stale-recovery-button");
            yield return PairType("account","qa_input");
            var account=netFields.First(f=>f.name=="Net·account");
            var password=netFields.First(f=>f.name=="Net·password");
            PairRequire(password.contentType==TMP_InputField.ContentType.Password &&
                password.text.Length==0 && account.isFocused,"masked-empty-password");
            bool Active(TMP_InputField f)=>f && f.isFocused &&
                EventSystem.current.currentSelectedGameObject==f.gameObject;

            // These are direct focus-routing and TMP callback checks. They do
            // not claim a physical Tab key or platform IME candidate window.
            NetTabField(false);
            yield return PairUntil("focus-tab-password",()=>Active(password),5);
            NetTabField(true);
            yield return PairUntil("focus-shift-tab-account",()=>Active(account),5);
            account.onSubmit.Invoke(account.text);
            yield return PairUntil("focus-enter-password",()=>Active(password),5);
            password.onSubmit.Invoke("");
            yield return null;
            PairRequire(netDanger && netStatusText && netStatusText.text.Contains("密码长度") &&
                !link.Busy && !link.HasToken && ScreenPage==Page.Login && account.text=="qa_input",
                "empty-password-correctable-no-network");
            yield return PairPicture("00-input");
            PairSet("account","");
        }
    }
}
#endif
