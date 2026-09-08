using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class EM_GIFRecorderPass : ScriptableRenderPass
{
	private string profilerTag;

	private RenderTargetIdentifier cameraColorTargetIdent;

	private RenderTexture targetBlit;

	public EM_GIFRecorderPass(string profilerTag, RenderPassEvent renderPassEvent)
	{
		this.profilerTag = profilerTag;
		base.renderPassEvent = renderPassEvent;
	}

	public void Setup(RenderTargetIdentifier cameraColorTargetIdent, RenderTexture targetBlit)
	{
		this.cameraColorTargetIdent = cameraColorTargetIdent;
		this.targetBlit = targetBlit;
	}

	// URP 17.5 removed the Configure/Execute compatibility virtuals; bodies kept verbatim from v3.10 but no longer invoked by the pipeline.
	public void Configure(CommandBuffer cmd, RenderTextureDescriptor cameraTextureDescriptor)
	{
	}

	public void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
	{
		CommandBuffer commandBuffer = CommandBufferPool.Get(profilerTag);
		commandBuffer.Clear();
		commandBuffer.Blit(cameraColorTargetIdent, targetBlit);
		context.ExecuteCommandBuffer(commandBuffer);
		commandBuffer.Clear();
		CommandBufferPool.Release(commandBuffer);
	}

	public override void FrameCleanup(CommandBuffer cmd)
	{
	}
}
