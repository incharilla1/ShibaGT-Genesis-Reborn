using ExitGames.Client.Photon;
using GorillaNetworking;
using GorillaTag.Audio;
using GorillaTagScripts;
using Photon.Pun;
using Photon.Realtime;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using ShibaGTGenesisReborn.Classes;
using ShibaGTGenesisReborn.Libs;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using System.Linq;

namespace ShibaGTGenesisReborn.Mods
{
    public partial class mods
    {
        public static void DontKickMe(bool enable)
        {
            Patches.AntiComputerKickPatch.Enabled = enable;
            PhotonNetworkController.Instance.disableAFKKick = enable;
        }

        public static void BDisconnect()
        {
            if (InputHandler.Instance.RightSecondary.IsPressed)
            {
                NetworkSystem.Instance.ReturnToSinglePlayer();
                PhotonNetwork.Disconnect();
            }
        }

        public static void SetPlayerName(string value)
        {
            string name = value.Trim();
            if (string.IsNullOrEmpty(name)) return;

            GorillaComputer computer = GorillaComputer.instance;
            computer.currentName = name;
            computer.savedName = name;
            computer.SetLocalNameTagText(name);
            NetworkSystem.Instance.SetMyNickName(name);
            PhotonNetwork.LocalPlayer.NickName = name;
            PlayerPrefs.SetString("playerName", name);
            PlayerPrefs.Save();
        }

        public static string lastmap;

        public static void JoinRandom()
        {
            PhotonNetworkController controller = PhotonNetworkController.Instance;
            if (controller == null) return;

            if (controller.currentJoinTrigger != null && !string.IsNullOrEmpty(controller.currentJoinTrigger.networkZone))
            {
                lastmap = controller.currentJoinTrigger.networkZone;
            }

            if (string.IsNullOrEmpty(lastmap))
            {
                lastmap = GorillaComputer.instance?.allowedMapsToJoin?.FirstOrDefault() ?? "forest";
            }

            GorillaNetworkJoinTrigger trigger = GorillaComputer.instance?.GetJoinTriggerForZone(lastmap);
            if (trigger == null && GorillaComputer.instance != null)
            {
                trigger = GorillaComputer.instance.GetJoinTriggerForZone("forest") ?? controller.currentJoinTrigger;
            }

            if (trigger != null && NetworkSystem.Instance != null && !NetworkSystem.Instance.InRoom)
            {
                controller.AttemptToJoinPublicRoom(trigger, GorillaNetworking.JoinType.Solo);
            }
        }

        public static void ConnectToRegion(string region)
        {
            if (PhotonNetwork.CloudRegion != region) PhotonNetwork.ConnectToRegion(region);
            NetworkSystem.Instance.currentRegionIndex = Array.IndexOf(NetworkSystem.Instance.regionNames, region);
        }

        private static void PushProperties(Hashtable properties)
        {
            if (!PhotonNetwork.InRoom) return;
            PhotonNetwork.NetworkingClient.LoadBalancingPeer.SendOperation(OperationCode.SetProperties,
                new Dictionary<byte, object> { { ParameterCode.Properties, properties }, { ParameterCode.ExpectedValues, null } }, SendOptions.SendReliable);
            GorillaScoreboardTotalUpdater.instance.UpdateActiveScoreboards();
        }

        public static void LockRoom(bool locked) => PushProperties(new Hashtable
        {
            { GamePropertyKey.IsOpen, !locked },
            { GamePropertyKey.MaxPlayers, locked ? PhotonNetworkController.Instance.currentJoinTrigger?.GetRoomSize(SubscriptionManager.IsLocalSubscribed()) ?? PhotonNetwork.CurrentRoom.MaxPlayers : 0 }
        });

        public static void HideRoom(bool hidden) => PushProperties(new Hashtable { { GamePropertyKey.IsVisible, !hidden } });

        private static string safeModeRoom;

        public static void SafeMode()
        {
            string room = NetworkSystem.Instance.InRoom ? NetworkSystem.Instance.RoomName : null;
            if (room == safeModeRoom) return;
            safeModeRoom = room;
            if (room != null) RPCProt();
        }

        public static bool RPCProt(/*bool experimental = false*/)
        {
            if (!NetworkSystem.Instance.InRoom) return false;

            try
            {
                MonkeAgent.instance.rpcErrorMax = int.MaxValue;
                MonkeAgent.instance.rpcCallLimit = int.MaxValue;
                MonkeAgent.instance.logErrorMax = int.MaxValue;
                MonkeAgent.instance.userDecayTime = 0f;

                MonkeAgent.instance.reportedPlayers?.Clear();
                MonkeAgent.instance.userRPCCalls?.Clear();

                Application.logMessageReceived -= MonkeAgent.instance.LogErrorCount;
                GorillaSlicerSimpleManager.UnregisterSliceable(MonkeAgent.instance, GorillaSlicerSimpleManager.UpdateStep.Update);

                PhotonNetwork.MaxResendsBeforeDisconnect = int.MaxValue;
                PhotonNetwork.QuickResends = int.MaxValue;

                PhotonNetwork.NetworkingClient.LoadBalancingPeer.SendOutgoingCommands();
                PhotonNetwork.SendAllOutgoingCommands();

                MonkeAgent.instance.logErrorCount = 0;
                MonkeAgent.instance.lastCheck = float.MaxValue;
                MonkeAgent.instance.reportCheckCooldown = float.MaxValue;
                MonkeAgent.instance.testAssault = false;
                MonkeAgent.instance._sendReport = false;
                MonkeAgent.instance._suspiciousPlayerId = "";
                MonkeAgent.instance._suspiciousPlayerName = "";
                MonkeAgent.instance._suspiciousReason = "";

                PhotonNetwork.NetworkingClient.LoadBalancingPeer.DisconnectTimeout = 60000;
                PhotonNetwork.NetworkingClient.LoadBalancingPeer.SentCountAllowance = int.MaxValue;

            }
            catch { return false; }

            return true;
        }

        public static void lbaction(GorillaPlayerLineButton.ButtonType type, NetPlayer player = null, bool? state = null)
        {
            if (type == GorillaPlayerLineButton.ButtonType.Mute)
            {
                Action<NetPlayer> mute = p =>
                {
                    if (p == null || string.IsNullOrEmpty(p.UserId)) return;

                    bool shouldMute = state ?? (PlayerPrefs.GetInt(p.UserId, 0) == 0);
                    int muteValue = shouldMute ? 1 : 0;
                    PlayerPrefs.SetInt(p.UserId, muteValue);

                    if (VRRigCache.Instance != null && VRRigCache.Instance.TryGetVrrig(p, out RigContainer rigContainer) && rigContainer != null)
                    {
                        rigContainer.hasManualMute = true;
                        rigContainer.SetMuted(RigContainer.MuteReason.Manual, shouldMute);
                        if (rigContainer.Rig != null)
                        {
                            rigContainer.Rig.muted = shouldMute;
                            if (rigContainer.Rig.voiceAudio != null)
                                rigContainer.Rig.voiceAudio.mute = shouldMute;
                        }
                        rigContainer.RefreshVoiceChat();
                    }

                    try { GorillaScoreboardTotalUpdater.ReportMute(p, muteValue); } catch { }

                    if (GorillaScoreboardTotalUpdater.allScoreboardLines != null)
                    {
                        foreach (var line in GorillaScoreboardTotalUpdater.allScoreboardLines)
                        {
                            if (line != null && (line.linePlayer?.UserId == p.UserId || line.playerActorNumber == p.ActorNumber))
                            {
                                line.PressButton(shouldMute, GorillaPlayerLineButton.ButtonType.Mute);
                                if (line.muteButton != null)
                                {
                                    line.muteButton.isOn = shouldMute;
                                    line.muteButton.UpdateColor();
                                }
                            }
                        }
                    }
                };

                if (player != null)
                    mute(player);
                else
                    foreach (NetPlayer otherPlayer in NetworkSystem.Instance.PlayerListOthers)
                        mute(otherPlayer);
            }
            else
            {
                Action<NetPlayer> report = p =>
                {
                    if (p == null || string.IsNullOrEmpty(p.UserId)) return;

                    string targetNickName = p.NickName ?? p.DefaultName ?? "GORILLA";
                    GorillaPlayerScoreboardLine.ReportPlayer(p.UserId, GorillaPlayerLineButton.ButtonType.Cheating, targetNickName);

                    if (GorillaScoreboardTotalUpdater.hasInstance && p.ActorNumber != -1)
                    {
                        var updater = GorillaScoreboardTotalUpdater.instance;
                        if (updater.reportDict.TryGetValue(p.ActorNumber, out var existingReports))
                        {
                            existingReports.cheating = true;
                            existingReports.pressedReport = true;
                            updater.reportDict[p.ActorNumber] = existingReports;
                        }
                        else
                        {
                            updater.reportDict[p.ActorNumber] = new GorillaScoreboardTotalUpdater.PlayerReports
                            {
                                cheating = true,
                                pressedReport = true
                            };
                        }
                    }

                    if (GorillaScoreboardTotalUpdater.allScoreboardLines != null)
                    {
                        foreach (var line in GorillaScoreboardTotalUpdater.allScoreboardLines)
                        {
                            if (line != null && line.linePlayer == p && line.reportButton != null)
                            {
                                line.reportButton.isOn = true;
                                line.reportButton.UpdateColor();
                            }
                        }
                    }
                };

                if (player != null)
                    report(player);
                else
                    foreach (NetPlayer otherPlayer in NetworkSystem.Instance.PlayerListOthers)
                        report(otherPlayer);
            }
        }

        private static float actionDelay;

        public static void MuteGun()
        {
            GunLib.StartGun(() =>
            {
                if (GunLib.LockedPlayer != null && !GunLib.LockedPlayer.isLocal && Time.time > actionDelay)
                {
                    NetPlayer player = RigManager.GetNetPlayerFromVRRig(GunLib.LockedPlayer);
                    if (player != null)
                    {
                        lbaction(GorillaPlayerLineButton.ButtonType.Mute, player, state: true);
                        actionDelay = Time.time + 0.5f;
                    }
                }
            }, true);
        }

        public static void UnmuteGun()
        {
            GunLib.StartGun(() =>
            {
                if (GunLib.LockedPlayer != null && !GunLib.LockedPlayer.isLocal && Time.time > actionDelay)
                {
                    NetPlayer player = RigManager.GetNetPlayerFromVRRig(GunLib.LockedPlayer);
                    if (player != null)
                    {
                        lbaction(GorillaPlayerLineButton.ButtonType.Mute, player, state: false);
                        actionDelay = Time.time + 0.5f;
                    }
                }
            }, true);
        }

        public static void MuteAll() => lbaction(GorillaPlayerLineButton.ButtonType.Mute, state: true);
        public static void UnmuteAll() => lbaction(GorillaPlayerLineButton.ButtonType.Mute, state: false);

        public static HashSet<VRRig> priorityVoiceTargets = new HashSet<VRRig>();
        private static readonly HashSet<VRRig> loudVoiceAppliedRigs = new HashSet<VRRig>();

        public static void PriorityVoiceGun()
        {
            GunLib.StartGun(() =>
            {
                if (GunLib.LockedPlayer != null && !GunLib.LockedPlayer.isLocal && Time.time > actionDelay)
                {
                    VRRig locked = GunLib.LockedPlayer;
                    string name = locked.Creator?.NickName ?? locked.playerNameVisible;

                    if (priorityVoiceTargets.Contains(locked))
                    {
                        priorityVoiceTargets.Remove(locked);
                        ResetRigVoice(locked);
                        ResetRigHighlight(locked);
                        NotificationLib.SendNotification(NotificationLib.NotificationType.Info, "Priority Voice Removed: " + name);
                    }
                    else
                    {
                        priorityVoiceTargets.Add(locked);
                        NotificationLib.SendNotification(NotificationLib.NotificationType.Enabled, "Priority Voice Added: " + name);
                    }
                    actionDelay = Time.time + 0.5f;
                }
            }, true);

            priorityVoiceTargets.RemoveWhere(r => r == null || !r.gameObject.activeInHierarchy || r.isLocal);

            if (priorityVoiceTargets.Count > 0)
            {
                foreach (VRRig rig in VRRigCache.ActiveRigs)
                {
                    if (rig == null || rig.isLocal) continue;

                    if (priorityVoiceTargets.Contains(rig))
                    {
                        ApplyPriorityVoice(rig);
                        HighlightRig(rig, Color.yellow);
                    }
                    else
                    {
                        AudioSource src = GetRigAudioSource(rig);
                        if (src != null) src.volume = 0.2f;
                    }
                }
            }
        }

        public static void PriorityVoiceDisable()
        {
            foreach (VRRig rig in VRRigCache.ActiveRigs)
            {
                if (rig == null || rig.isLocal) continue;
                ResetRigVoice(rig);
                ResetRigHighlight(rig);
            }
            priorityVoiceTargets.Clear();
        }

        public static void LoudVoiceAll()
        {
            loudVoiceAppliedRigs.RemoveWhere(rig => rig == null || !rig.gameObject.activeInHierarchy);
            foreach (VRRig rig in VRRigCache.ActiveRigs)
            {
                if (rig == null || rig.isLocal) continue;
                if (loudVoiceAppliedRigs.Add(rig)) ApplyPriorityVoice(rig);
            }
        }

        public static void DisableLoudVoiceAll()
        {
            foreach (VRRig rig in VRRigCache.ActiveRigs)
            {
                if (rig == null || rig.isLocal) continue;
                ResetRigVoice(rig);
            }
            loudVoiceAppliedRigs.Clear();
        }

        private static void HighlightRig(VRRig rig, Color color)
        {
            if (rig?.mainSkin?.material != null)
            {
                rig.mainSkin.material.shader = TextShader;
                rig.mainSkin.material.color = color;
            }
        }

        private static void ResetRigHighlight(VRRig rig)
        {
            if (rig?.mainSkin?.material != null)
            {
                rig.mainSkin.material.shader = Shader.Find("GorillaTag/UberShader");
                rig.mainSkin.material.color = rig.playerColor;
            }
        }

        private static AudioSource GetRigAudioSource(VRRig rig)
        {
            if (rig == null) return null;
            if (rig.voiceAudio != null) return rig.voiceAudio;
            var speaker = rig.GetComponentInChildren<Speaker>() ?? rig.GetComponentInChildren<GTSpeaker>();
            if (speaker != null)
            {
                var src = speaker.GetComponent<AudioSource>();
                if (src != null) return src;
            }
            return rig.GetComponentInChildren<AudioSource>();
        }

        private static void ApplyPriorityVoice(VRRig rig)
        {
            AudioSource src = GetRigAudioSource(rig);
            if (src != null && (src.volume != 1f || src.spatialBlend != 0f || src.minDistance != 500f || src.maxDistance != 1000f))
            {
                src.volume = 1f;
                src.spatialBlend = 0f;
                src.minDistance = 500f;
                src.maxDistance = 1000f;
            }
        }

        private static void ResetRigVoice(VRRig rig)
        {
            AudioSource src = GetRigAudioSource(rig);
            if (src != null)
            {
                src.volume = 1f;
                src.spatialBlend = 1f;
                src.minDistance = 1f;
                src.maxDistance = 30f;
            }
        }

        internal static GTRecorder GetActiveGTRecorder()
        {
            if (NetworkSystem.Instance?.LocalRecorder is GTRecorder netGt) return netGt;
            if (NetworkSystem.Instance?.LocalRecorder != null)
            {
                GTRecorder comp = NetworkSystem.Instance.LocalRecorder.GetComponent<GTRecorder>();
                if (comp != null) return comp;
            }
            if (NetworkSystem.Instance?.VoiceConnection?.PrimaryRecorder is GTRecorder voiceGt) return voiceGt;
            if (NetworkSystem.Instance?.VoiceConnection?.PrimaryRecorder != null)
            {
                GTRecorder comp = NetworkSystem.Instance.VoiceConnection.PrimaryRecorder.GetComponent<GTRecorder>();
                if (comp != null) return comp;
            }
            if (GorillaTagger.Instance.myRecorder is GTRecorder myGt) return myGt;
            if (GorillaTagger.Instance.myRecorder != null)
            {
                GTRecorder comp = GorillaTagger.Instance.myRecorder.GetComponent<GTRecorder>();
                if (comp != null) return comp;
            }
            return Object.FindFirstObjectByType<GTRecorder>();
        }

        private static bool micMuted;
        private static bool micTransmit;
        private static float micVolume = 1f;

        public static void LoudMicrophone(float volumeMultiplier = 15f)
        {
            if (!NetworkSystem.Instance.InRoom) return;
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            micVolume = volumeMultiplier;
            recorder.AllowVolumeAdjustment = true;
            recorder.VolumeAdjustment = micMuted ? 0f : micVolume;
        }

        public static void ResetMicrophoneVolume()
        {
            GTRecorder recorder = GetActiveGTRecorder();
            micVolume = 1f;
            if (recorder == null) return;

            recorder.AllowVolumeAdjustment = micMuted;
            recorder.VolumeAdjustment = micMuted ? 0f : 1f;
        }

        public static void MuteMicrophone()
        {
            if (!NetworkSystem.Instance.InRoom) return;
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            if (!micMuted) micTransmit = recorder.TransmitEnabled;
            micMuted = true;
            recorder.AllowVolumeAdjustment = true;
            recorder.VolumeAdjustment = 0f;
            recorder.TransmitEnabled = false;

            GorillaTagger.Instance.offlineVRRig.shouldSendSpeakingLoudness = false;
        }

        public static void UnmuteMicrophone()
        {
            GTRecorder recorder = GetActiveGTRecorder();
            bool wasMuted = micMuted;
            micMuted = false;
            if (recorder == null) return;

            recorder.AllowVolumeAdjustment = micVolume != 1f;
            recorder.VolumeAdjustment = micVolume;
            if (wasMuted) recorder.TransmitEnabled = micTransmit;

            GorillaTagger.Instance.offlineVRRig.shouldSendSpeakingLoudness = true;
        }

        public static bool microphoneEchoForOthers;
        public static float echoDelaySeconds = 0.25f;
        public static float echoDecayFactor = 0.55f;
        public static bool robotMic;
        public static bool radioMic;
        public static bool bitcrushMic;
        public static bool underwaterMic;
        public static bool stutterMic;
        public static bool harmonizerMic;
        public static bool cleanMic;
        [Setting] public static bool antiEarrape = true;

        public static void MicrophoneEcho(bool enableEcho = true)
        {
            microphoneEchoForOthers = enableEcho;
        }

        public static void HearSelf(bool enable = true)
        {
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            if (recorder.DebugEchoMode != enable)
                recorder.DebugEchoMode = enable;
        }

        public static void SetMicrophonePitch(float pitch)
        {
            if (!NetworkSystem.Instance.InRoom) return;
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            recorder.AllowPitchAdjustment = true;
            recorder.PitchAdjustment = pitch;
        }

        public static void ResetMicrophonePitch()
        {
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            recorder.AllowPitchAdjustment = false;
            recorder.PitchAdjustment = 1f;
        }

        private static bool savedNoiseVoiceDetection;
        private static float savedNoiseVoiceDetectionThreshold = 0.07f;
        private static int savedNoiseVoiceDetectionDelayMs = 500;
        private static int savedNoiseBitrate = 30000;
        private static bool savedNoiseAllowVolume;
        private static float savedNoiseVolume = 1f;

        public static void NoiseCancellation()
        {
            if (!NetworkSystem.Instance.InRoom) return;
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            savedNoiseVoiceDetection = recorder.VoiceDetection;
            savedNoiseVoiceDetectionThreshold = recorder.VoiceDetectionThreshold;
            savedNoiseVoiceDetectionDelayMs = recorder.VoiceDetectionDelayMs;
            savedNoiseBitrate = recorder.Bitrate;
            savedNoiseAllowVolume = recorder.AllowVolumeAdjustment;
            savedNoiseVolume = recorder.VolumeAdjustment;

            recorder.VoiceDetection = true;
            recorder.VoiceDetectionThreshold = 0.035f;
            recorder.VoiceDetectionDelayMs = 150;
            recorder.Bitrate = 64000;
            recorder.TransmitEnabled = true;
            recorder.AllowVolumeAdjustment = false;
            recorder.VolumeAdjustment = 1f;
            recorder.AllowPitchAdjustment = false;
            recorder.PitchAdjustment = 1f;
        }

        public static void DisableNoiseCancellation()
        {
            if (!NetworkSystem.Instance.InRoom) return;
            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder == null) return;

            recorder.VoiceDetection = savedNoiseVoiceDetection;
            recorder.VoiceDetectionThreshold = savedNoiseVoiceDetectionThreshold;
            recorder.VoiceDetectionDelayMs = savedNoiseVoiceDetectionDelayMs;
            recorder.Bitrate = savedNoiseBitrate;
            recorder.AllowVolumeAdjustment = savedNoiseAllowVolume;
            recorder.VolumeAdjustment = savedNoiseVolume;
        }

        public static void FixMicrophone()
        {
            foreach (string name in new[] { "Loud Microphone", "Earrape Mic", "Mute Microphone", "Microphone Echo", "Chipmunk Mic", "Deep Voice Mic", "Robot Mic", "Radio Mic", "8-Bit Mic", "Underwater Mic", "Stutter Mic", "Voice Harmonizer", "Clean Microphone", "Hear Self" })
            {
                Classes.ButtonInfo button = Menu.Main.GetIndex(name);
                button.enabled = false;
            }
            Custom.SoundboardManager.Stop();
            micMuted = false;
            micVolume = 1f;
            microphoneEchoForOthers = false;
            robotMic = false;
            radioMic = false;
            bitcrushMic = false;
            underwaterMic = false;
            stutterMic = false;
            harmonizerMic = false;
            cleanMic = false;

            GTRecorder recorder = GetActiveGTRecorder();
            if (recorder != null)
            {
                recorder.SourceType = Recorder.InputSourceType.Microphone;
                recorder.AudioClip = null;
                recorder.DebugEchoMode = false;
                recorder.TransmitEnabled = true;
                recorder.VoiceDetection = true;
                recorder.VoiceDetectionThreshold = 0.07f;
                recorder.VoiceDetectionDelayMs = 500;
                recorder.RecordOnlyWhenJoined = true;
                recorder.StopRecordingWhenPaused = false;
                recorder.AllowVolumeAdjustment = false;
                recorder.VolumeAdjustment = 1f;
                recorder.AllowPitchAdjustment = false;
                recorder.PitchAdjustment = 1f;
                recorder.RestartRecording(true);
            }

            GorillaTagger.Instance.offlineVRRig.remoteUseReplacementVoice = false;
            GorillaTagger.Instance.offlineVRRig.localUseReplacementVoice = false;
            GorillaTagger.Instance.offlineVRRig.shouldSendSpeakingLoudness = true;

            if (GorillaComputer.instance != null)
            {
                GorillaComputer.instance.voiceChatOn = "TRUE";
            }
        }

        public static void ReportGun()
        {
            GunLib.StartGun(() =>
            {
                if (GunLib.LockedPlayer != null && !GunLib.LockedPlayer.isLocal && Time.time > actionDelay)
                {
                    NetPlayer player = RigManager.GetNetPlayerFromVRRig(GunLib.LockedPlayer);
                    if (player != null)
                    {
                        lbaction(GorillaPlayerLineButton.ButtonType.Cheating, player);
                        actionDelay = Time.time + 0.3f;
                    }
                }
            }, true);
        }

        public static void ReportAll() => lbaction(GorillaPlayerLineButton.ButtonType.Cheating);

        public static void CopyPlayerIdentity()
        {
            GunLib.StartGun(() =>
            {
                if (GunLib.LockedPlayer != null && !GunLib.LockedPlayer.isLocal)
                {
                    string targetName = GunLib.LockedPlayer.Creator != null ? GunLib.LockedPlayer.Creator.NickName : GunLib.LockedPlayer.playerNameVisible;
                    if (!string.IsNullOrEmpty(targetName))
                    {
                        NetworkSystem.Instance.SetMyNickName(targetName);
                        GorillaComputer.instance.currentName = targetName;
                        GorillaComputer.instance.savedName = targetName;
                        GorillaTagger.Instance.offlineVRRig.SetNameTagText(targetName);
                        PhotonNetwork.LocalPlayer.NickName = targetName;
                        PlayerPrefs.SetString("playerName", targetName);
                    }

                    Color targetColor = GunLib.LockedPlayer.playerColor;
                    GorillaTagger.Instance.myVRRig.SendRPC("RPC_InitializeNoobMaterial", RpcTarget.All, targetColor.r, targetColor.g, targetColor.b);
                    PlayerPrefs.SetFloat("redValue", targetColor.r);
                    PlayerPrefs.SetFloat("greenValue", targetColor.g);
                    PlayerPrefs.SetFloat("blueValue", targetColor.b);
                    PlayerPrefs.Save();
                    VRRig.LocalRig.SetColor(targetColor);
                    GorillaTagger.Instance.offlineVRRig.SetColor(targetColor);
                }
            }, true);
        }

        public static async void LobbyHop()
        {
            if (PhotonNetworkController.Instance.currentJoinTrigger?.networkZone != null)
                lastmap = PhotonNetworkController.Instance.currentJoinTrigger.networkZone;

            await NetworkSystem.Instance.ReturnToSinglePlayer();
            PhotonNetworkController.Instance.AttemptToJoinPublicRoom(GorillaComputer.instance.GetJoinTriggerForZone(lastmap ?? "forest"), GorillaNetworking.JoinType.Solo);
        }

        public static async void RejoinRoom()
        {
            if (!NetworkSystem.Instance.InRoom) return;

            string roomName = NetworkSystem.Instance.RoomName;
            RoomConfig config = NetworkSystem.Instance.CurrentRoom;

            if (string.IsNullOrEmpty(roomName)) return;

            await NetworkSystem.Instance.ReturnToSinglePlayer();

            if (config != null)
                await NetworkSystem.Instance.ConnectToRoom(roomName, config);
            else
                PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(roomName, GorillaNetworking.JoinType.Solo);
        }

        public static async void CreateRoom()
        {
            PhotonNetworkController controller = PhotonNetworkController.Instance;
            GorillaComputer computer = GorillaComputer.instance;
            string[] allowedMaps = computer.allowedMapsToJoin;
            if (allowedMaps == null || allowedMaps.Length == 0) return;

            int mapIndex = Mathf.Clamp(computer.groupMapJoinIndex, 0, allowedMaps.Length - 1);
            GorillaNetworkJoinTrigger joinTrigger = computer.GetJoinTriggerForZone(allowedMaps[mapIndex]);
            if (joinTrigger == null) return;
            lastmap = joinTrigger.networkZone;

            if (NetworkSystem.Instance.InRoom)
                await NetworkSystem.Instance.ReturnToSinglePlayer();

            if (PlayFab.PlayFabClientAPI.IsClientLoggedIn())
                controller.playFabAuthenticator?.SetDisplayName(NetworkSystem.Instance.GetMyNickName());

            string roomName = NetworkSystem.GetRandomRoomName();
            RoomConfig config = RoomConfig.AnyPublicConfig();
            config.MaxPlayers = joinTrigger.GetRoomSize(false);

            ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable
            {
                { "gameMode", joinTrigger.GetFullDesiredGameModeString() },
                { "platform", controller.platformTag },
                { "queueName", computer.currentQueue },
                { "language", "en-US" },
                { "fan_club", "false" }
            };

            GorillaNetworking.ScheduledEvents.ScheduledEventMatchmaking.ApplyScheduledEventStateToHashes(props, out ExitGames.Client.Photon.Hashtable searchFilter);
            config.CustomProps = props;
            config.SearchFilter = searchFilter;

            await NetworkSystem.Instance.ConnectToRoom(roomName, config);
        }

        public static void FollowMeBro()
        {
            GorillaComputer computer = GorillaComputer.instance;
            string[] allowedMaps = computer.allowedMapsToJoin;
            if (allowedMaps.Length == 0) return;

            int mapIndex = Mathf.Clamp(computer.groupMapJoinIndex, 0, allowedMaps.Length - 1);
            GorillaNetworkJoinTrigger joinTrigger = computer.GetJoinTriggerForZone(allowedMaps[mapIndex]);

            PhotonNetworkController controller = PhotonNetworkController.Instance;
            GorillaFriendCollider friendCollider = computer.friendJoinCollider;
            int others = friendCollider.playerIDsCurrentlyTouching.Count;
            if (friendCollider.playerIDsCurrentlyTouching.Contains(NetworkSystem.Instance.LocalPlayer.UserId)) others--;
            if (others < 1) return;
            if (FriendshipGroupDetection.Instance.IsInParty)
            {
                if (joinTrigger.CanPartyJoin())
                {
                    SaevGroupReturn(friendCollider);
                    controller.AttemptToJoinPublicRoom(joinTrigger, GorillaNetworking.JoinType.ForceJoinWithParty);
                }
                return;
            }

            if (!NetworkSystem.Instance.InRoom || !NetworkSystem.Instance.SessionIsPrivate) return;
            SaevGroupReturn(friendCollider);

            controller.SetFriendIDList(friendCollider.playerIDsCurrentlyTouching);
            controller.shuffler = UnityEngine.Random.Range(0, 99).ToString().PadLeft(2, '0') + UnityEngine.Random.Range(0, 99999999).ToString().PadLeft(8, '0');
            controller.keyStr = UnityEngine.Random.Range(0, 99999999).ToString().PadLeft(8, '0');
            object[] followData = { controller.shuffler, controller.keyStr };
            foreach (NetPlayer player in RoomSystem.PlayersInRoom)
            {
                if (player != NetworkSystem.Instance.LocalPlayer && friendCollider.playerIDsCurrentlyTouching.Contains(player.UserId))
                    RoomSystem.SendEvent(4, followData, new NetEventOptions { TargetActors = new[] { player.ActorNumber } }, false);
            }

            PhotonNetwork.SendAllOutgoingCommands();
            controller.AttemptToJoinPublicRoom(joinTrigger, GorillaNetworking.JoinType.JoinWithNearby);
        }

        private static async void SaevGroupReturn(GorillaFriendCollider friendCollider)
        {
            string room = NetworkSystem.Instance.RoomName;
            if (string.IsNullOrEmpty(room)) return;

            List<string> group = friendCollider.playerIDsCurrentlyTouching.Select(x => x.UserID).ToList();
            group.Remove(NetworkSystem.Instance.LocalPlayer.UserId);
            if (group.Count == 0) return;

            float timeout = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < timeout)
            {
                await System.Threading.Tasks.Task.Delay(250);
                if (!NetworkSystem.Instance.InRoom || NetworkSystem.Instance.RoomName == room)
                    continue;

                int joined = 0;
                foreach (NetPlayer player in RoomSystem.PlayersInRoom)
                {
                    if (group.Contains(player.UserId))
                        joined++;
                }

                if (joined <= group.Count / 2)
                    continue;

                await NetworkSystem.Instance.ReturnToSinglePlayer();
                PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(room, GorillaNetworking.JoinType.Solo);
                return;
            }
        }

        private static GameObject objects;
        private static Material material;
        private static readonly LineRenderer[] lines = new LineRenderer[12];
        private static readonly Vector3[] corners = new Vector3[8];
        private static readonly int[,] edges =
        {
            { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 },
            { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 },
            { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }
        };

        public static void highlightFriendBound()
        {
            GorillaComputer computer = GorillaComputer.instance;
            Collider collider = computer?.friendJoinCollider?.GetComponent<BoxCollider>();
            collider ??= computer?.friendJoinCollider?.GetComponent<CapsuleCollider>();
            if (collider == null)
            {
                objects?.SetActive(false);
                return;
            }

            if (objects == null)
            {
                objects = new GameObject("boiii");
                material = new Material(Shader.Find("GUI/Text Shader"));
                for (int i = 0; i < lines.Length; i++)
                {
                    GameObject edge = new GameObject("Edge");
                    edge.transform.SetParent(objects.transform);
                    LineRenderer line = edge.AddComponent<LineRenderer>();
                    line.useWorldSpace = true;
                    line.positionCount = 2;
                    line.startWidth = 0.012f;
                    line.endWidth = 0.012f;
                    line.startColor = Color.cyan;
                    line.endColor = Color.cyan;
                    line.sharedMaterial = material;
                    lines[i] = line;
                }
            }

            objects.SetActive(true);
            Bounds bounds = collider.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            corners[0] = new Vector3(min.x, min.y, min.z);
            corners[1] = new Vector3(max.x, min.y, min.z);
            corners[2] = new Vector3(max.x, min.y, max.z);
            corners[3] = new Vector3(min.x, min.y, max.z);
            corners[4] = new Vector3(min.x, max.y, min.z);
            corners[5] = new Vector3(max.x, max.y, min.z);
            corners[6] = new Vector3(max.x, max.y, max.z);
            corners[7] = new Vector3(min.x, max.y, max.z);

            for (int i = 0; i < lines.Length; i++)
            {
                lines[i].SetPosition(0, corners[edges[i, 0]]);
                lines[i].SetPosition(1, corners[edges[i, 1]]);
            }
        }

        public static void fuckoffFriendBounds()
        {
            if (objects == null) return;
            Object.Destroy(objects);
            objects = null;
            Object.Destroy(material);
            material = null;
            Array.Clear(lines, 0, lines.Length);
        }

        public static void AntiModerator()
        {
            if (!NetworkSystem.Instance.InRoom) return;

            foreach (VRRig rig in VRRigCache.ActiveRigs)
            {
                if (HasModeratorCosmetics(rig))
                {
                    NetworkSystem.Instance.ReturnToSinglePlayer();
                    PhotonNetwork.Disconnect();
                    break;
                }
            }
        }

        public static void HideOnLeaderboard()
        {
            if (!NetworkSystem.Instance.InRoom) return;

            NetPlayer localPlayer = NetworkSystem.Instance.LocalPlayer;
            if (localPlayer == null) return;

            foreach (GorillaScoreBoard sb in GorillaScoreboardTotalUpdater.allScoreboards)
            {
                if (sb?.lines == null) continue;
                for (int i = 0; i < sb.lines.Count; i++)
                {
                    GorillaPlayerScoreboardLine line = sb.lines[i];
                    if (line?.linePlayer == localPlayer)
                    {
                        if (line.playerName != null)
                            line.playerName.text = "gorilla" + UnityEngine.Random.Range(1000, 9999);
                        if (line.playerSwatch != null)
                            line.playerSwatch.color = Color.white;
                    }
                }
            }
        }
    }
}
