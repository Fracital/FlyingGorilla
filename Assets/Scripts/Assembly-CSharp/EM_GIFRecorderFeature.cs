using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class EM_GIFRecorderFeature : ScriptableRendererFeature
{
	[Serializable]
	public class Settings
	{
		public bool IsEnabled = true;

		public RenderPassEvent WhenToInsert = RenderPassEvent.AfterRendering;
	}

	public Settings settings;

	private EM_GIFRecorderPass gifRecorderPass;

	private static Dictionary<Camera, RenderTexture> cameraTargetRTDict = new Dictionary<Camera, RenderTexture>();

	public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
	{
		if (!settings.IsEnabled)
		{
			return;
		}
		RenderTexture blitRT = GetBlitRT(renderingData.cameraData.camera);
		if (!(blitRT == null))
		{
			// URP 17.5 removed ScriptableRenderer.cameraColorTarget; the builtin identifier is the closest equivalent.
			gifRecorderPass.Setup(BuiltinRenderTextureType.CameraTarget, blitRT);
			renderer.EnqueuePass(gifRecorderPass);
		}
	}

	public static RenderTexture GetBlitRT(Camera camera)
	{
		if (cameraTargetRTDict.ContainsKey(camera))
		{
			return cameraTargetRTDict[camera];
		}
		return null;
	}

	public static void SetBlitRT(Camera camera, RenderTexture rt)
	{
		if (!cameraTargetRTDict.ContainsKey(camera))
		{
			cameraTargetRTDict.Add(camera, null);
		}
		cameraTargetRTDict[camera] = rt;
	}

	public override void Create()
	{
		gifRecorderPass = new EM_GIFRecorderPass("EM_GifRecorderPass", settings.WhenToInsert);
	}
}
