using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ClickableTransparentOverlay.Win32;
using ImGuiNET;

namespace NearestEnemyHighlight;

public static class KeybindCapture
{
	private class KeyCaptureState
	{
		public bool IsCapturing { get; set; }

		public bool CapturedCtrl { get; set; }

		public bool CapturedAlt { get; set; }

		public bool CapturedShift { get; set; }

		public bool CapturedWin { get; set; }

		public VK CapturedKey
		{
			[CompilerGenerated]
			get
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				return field;
			}
			[CompilerGenerated]
			set
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0002: Unknown result type (might be due to invalid IL or missing references)
				field = value;
			}
		}

		public bool HasCapturedKey { get; set; }

		public DateTime LastCaptureTime { get; set; }

		public KeyCaptureState()
		{
			//IL_0003: Unknown result type (might be due to invalid IL or missing references)
			CapturedKey = (VK)49;
		}
	}

	private static readonly Dictionary<int, KeyCaptureState> captureStates = new Dictionary<int, KeyCaptureState>();

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	public static bool DrawKeybindCapture(int id, KeyAction currentAction, string buttonText = null)
	{
		//IL_02b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f5: Unknown result type (might be due to invalid IL or missing references)
		if (buttonText == null)
		{
			buttonText = "设置快捷键：" + currentAction.GetDisplayString();
		}
		bool result = false;
		if (!captureStates.ContainsKey(id))
		{
			captureStates[id] = new KeyCaptureState();
		}
		KeyCaptureState keyCaptureState = captureStates[id];
		if (ImGui.Button($"{buttonText}##capture{id}"))
		{
			ImGui.OpenPopup($"KeybindCapture{id}");
			keyCaptureState.IsCapturing = false;
		}
		if (ImGui.BeginPopup($"KeybindCapture{id}"))
		{
			ImGui.Text("快捷键设置");
			ImGui.Separator();
			if (ImGui.Button(keyCaptureState.IsCapturing ? "停止录制##KBC_Toggle" : "开始录制##KBC_Toggle"))
			{
				keyCaptureState.IsCapturing = !keyCaptureState.IsCapturing;
				if (keyCaptureState.IsCapturing)
				{
					keyCaptureState.HasCapturedKey = false;
					keyCaptureState.LastCaptureTime = DateTime.Now;
				}
			}
			if (keyCaptureState.IsCapturing)
			{
				ImGui.Text("请按下任意组合键...");
				bool flag = false;
				for (int i = 8; i <= 255; i++)
				{
					if (i != 16 && i != 17 && i != 18 && i != 91 && i != 92 && (GetAsyncKeyState(i) & 0x8000) != 0 && !flag)
					{
						keyCaptureState.CapturedCtrl = (GetAsyncKeyState(17) & 0x8000) != 0;
						keyCaptureState.CapturedAlt = (GetAsyncKeyState(18) & 0x8000) != 0;
						keyCaptureState.CapturedShift = (GetAsyncKeyState(16) & 0x8000) != 0;
						keyCaptureState.CapturedWin = (GetAsyncKeyState(91) & 0x8000) != 0 || (GetAsyncKeyState(92) & 0x8000) != 0;
						if (Enum.IsDefined(typeof(VK), i))
						{
							keyCaptureState.CapturedKey = (VK)i;
							keyCaptureState.HasCapturedKey = true;
							keyCaptureState.IsCapturing = false;
							flag = true;
						}
					}
				}
			}
			if (keyCaptureState.HasCapturedKey)
			{
				ImGui.Separator();
				ImGui.Text("已撷取：");
				string text = "";
				if (keyCaptureState.CapturedCtrl)
				{
					text += "CTRL+";
				}
				if (keyCaptureState.CapturedAlt)
				{
					text += "ALT+";
				}
				if (keyCaptureState.CapturedShift)
				{
					text += "SHIFT+";
				}
				if (keyCaptureState.CapturedWin)
				{
					text += "WIN+";
				}
				text += ((object)keyCaptureState.CapturedKey/*cast due to constrained. prefix*/).ToString().Replace("KEY_", "");
				ImGui.Text(text);
				if (ImGui.Button("应用##KBC_Apply"))
				{
					currentAction.Key = keyCaptureState.CapturedKey;
					currentAction.UseCtrl = keyCaptureState.CapturedCtrl;
					currentAction.UseAlt = keyCaptureState.CapturedAlt;
					currentAction.UseShift = keyCaptureState.CapturedShift;
					currentAction.UseWin = keyCaptureState.CapturedWin;
					result = true;
					ImGui.CloseCurrentPopup();
				}
				ImGui.SameLine();
			}
			if (ImGui.Button("取消##KBC_Cancel"))
			{
				ImGui.CloseCurrentPopup();
			}
			ImGui.EndPopup();
		}
		return result;
	}
}
