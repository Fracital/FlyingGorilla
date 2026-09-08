namespace EasyMobile
{
	public delegate SavedGameConflictResolutionStrategy SavedGameConflictResolver(SavedGame baseVersion, byte[] baseVersionData, SavedGame remoteVersion, byte[] remoteVersionData);
}
