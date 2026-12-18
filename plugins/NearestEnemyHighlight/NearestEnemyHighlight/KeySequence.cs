using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace NearestEnemyHighlight;

public class KeySequence
{
	private volatile bool isExecuting;

	private volatile bool isCancelled;

	[JsonProperty]
	public List<KeyAction> Actions { get; set; }

	[JsonIgnore]
	public bool IsExecuting => isExecuting;

	[JsonIgnore]
	public bool HasActions
	{
		get
		{
			if (Actions != null)
			{
				return Actions.Count > 0;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool IsCancelled => isCancelled;

	public KeySequence()
	{
		Actions = new List<KeyAction>();
	}

	public KeySequence(KeySequence other)
	{
		Actions = new List<KeyAction>();
		if (other?.Actions == null)
		{
			return;
		}
		foreach (KeyAction action in other.Actions)
		{
			Actions.Add(new KeyAction(action));
		}
	}

	public string GetSummary()
	{
		if (!HasActions)
		{
			return "No actions";
		}
		if (Actions.Count == 1)
		{
			return Actions[0].GetDisplayString();
		}
		return $"{Actions.Count} actions: {string.Join(" → ", from a in Actions.Take(3)
			select a.GetDisplayString())}{((Actions.Count > 3) ? "..." : "")}";
	}

	public void Cancel()
	{
		isCancelled = true;
	}

	public async Task Execute(Action<string> logger = null, Action onCompleted = null)
	{
		if (isExecuting || !HasActions)
		{
			return;
		}
		isExecuting = true;
		try
		{
			isCancelled = false;
			foreach (KeyAction action in Actions)
			{
				if (isCancelled)
				{
					logger?.Invoke("Sequence execution cancelled");
					break;
				}
				if (action.DelayMs > 0)
				{
					await Task.Delay(action.DelayMs);
					if (isCancelled)
					{
						logger?.Invoke("Sequence execution cancelled during delay");
						break;
					}
				}
				bool flag = action.Execute();
				logger?.Invoke("Executed " + action.GetDisplayString() + ": " + (flag ? "Success" : "Failed"));
				await Task.Delay(10);
			}
		}
		catch (Exception ex)
		{
			logger?.Invoke("KeySequence execution error: " + ex.Message);
		}
		finally
		{
			isExecuting = false;
			onCompleted?.Invoke();
		}
	}

	public void AddAction(KeyAction action)
	{
		if (Actions == null)
		{
			Actions = new List<KeyAction>();
		}
		Actions.Add(action);
	}

	public void RemoveAction(int index)
	{
		if (Actions != null && index >= 0 && index < Actions.Count)
		{
			Actions.RemoveAt(index);
		}
	}

	public void Clear()
	{
		Actions?.Clear();
	}
}
