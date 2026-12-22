using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        readonly List<TMP_InputField> netFields = new List<TMP_InputField>(4);
        TMP_InputField netFocusFrom, netFocusTo;
        int netFocusFrame, netFieldExit = -1;

        void NetBeginFields()
        {
            netFields.Clear();
            netFocusFrom = netFocusTo = null;
            netFieldExit = -1;
        }

        void NetRegisterField(TMP_InputField field, string key)
        {
            netFields.Add(field);
            field.onDeselect.AddListener(_ => {
                if (netFields.Contains(field)) netFieldExit = Time.frameCount;
            });
            // Let TMP commit the active IME candidate and own the Return event.
            // The next field is selected only after TMP finishes deactivation.
            field.onSubmit.AddListener(_ => {
                if (!NetScreen || link.Busy || !field || !field.gameObject.activeInHierarchy) return;
                int index = netFields.IndexOf(field);
                if (index < 0) return;
                if (index+1 < netFields.Count)
                {
                    netFocusFrom = field;
                    netFocusTo = netFields[index+1];
                    netFocusFrame = Time.frameCount + 1;
                }
                else if (key == "password" && ScreenPage == Page.Login && netAuth == 0) NetAuthenticate();
                else if (key == "search" && netTab == HubTab.Browse) NetFind();
                else if (key == "roomkey" && netTab == HubTab.Join) NetJoinCurrent();
                // Creating accounts, filing appeals and contacting other players
                // still require an explicit button press.
            });
        }

        int NetFieldIndex()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            for (int i=0;i<netFields.Count;i++)
                if (netFields[i] && (netFields[i].isFocused || netFields[i].gameObject == selected)) return i;
            return -1;
        }

        void NetFocus(TMP_InputField field)
        {
            if (!field || !field.isActiveAndEnabled || !field.interactable || !EventSystem.current) return;
            EventSystem.current.SetSelectedGameObject(field.gameObject);
            BridgeUI.Activate(field);
        }

        void NetTabField(bool reverse)
        {
            if (!NetScreen || link.Busy || netFields.Count == 0) return;
            netFocusFrom = netFocusTo = null;
            int current = NetFieldIndex();
            int next = current < 0 ? reverse ? netFields.Count-1 : 0 :
                (current + (reverse ? netFields.Count-1 : 1)) % netFields.Count;
            NetFocus(netFields[next]);
        }

        void NetFieldFrame()
        {
            if (netFields.Count == 0 || link.Busy) return;
            var k = Keyboard.current;
            if (!link.IsCheck && k != null && k.tabKey.wasPressedThisFrame)
            {
                NetTabField(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed);
                return;
            }
            if (!netFocusTo || Time.frameCount < netFocusFrame) return;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (!selected || netFocusFrom && selected==netFocusFrom.gameObject) NetFocus(netFocusTo);
            netFocusFrom = netFocusTo = null;
        }

        bool NetFinishTyping()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return false;
            if (NetFieldIndex()<0 && netFieldExit != Time.frameCount) return false;
            netFocusFrom = netFocusTo = null;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            return true;
        }

        void NetRememberChoice()
        {
            if (link.Busy || link.IsCheck) return;
            netRemember = !netRemember;
            if (!netRemember) link.Forget(false);
            netShowSaved = netRemember && link.Contact(netUrl,true,netRemember) && link.Stored;
            Open(Page.Login);
        }

        void NetResumeSaved()
        {
            if (link.Busy || link.IsCheck || !netRemember) return;
            if (!link.Contact(netUrl,true,netRemember))
            {
                NetNotice("请输入 HTTPS 根地址，本机可用回环 HTTP",true);
                return;
            }
            if (!link.Stored || !link.HasToken)
            {
                NetNotice("该地址没有已保存的会话，请输入账号密码",true);
                return;
            }
            NetSend("me");
        }
    }
}
