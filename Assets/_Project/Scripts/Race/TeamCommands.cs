using System;
using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Race
{
    public enum GameMode { Solo, Coop }

    public enum CommandType
    {
        CallBox, NextCompound, ChangeNose, TeamOrder, ErsMode, EngineMode, BrakeBias, Radio,
        FixFault, FaultMiss, SelectStation, SetupFuel, SetupTyre, ConfirmSetup, ChangeRearWing,
    }

    /// <summary>One crew action. Small and serialisable so it can travel over the network unchanged.</summary>
    [Serializable]
    public struct TeamCommand
    {
        public CommandType type;
        public CrewRole from;
        public int i;
        public float f;
        public string s;
    }

    /// <summary>
    /// Where crew commands go. Solo / same machine: <see cref="LocalTransport"/> applies them at once. For online
    /// co-op a Netcode transport sends them to the host (the driver's machine), which applies them and replicates
    /// the resulting race state - the UI code doesn't change.
    /// </summary>
    public interface ICommandTransport
    {
        void Send(TeamCommand command);
        event Action<TeamCommand> Received;
    }

    public class LocalTransport : ICommandTransport
    {
        public event Action<TeamCommand> Received;
        public void Send(TeamCommand command) => Received?.Invoke(command);
    }

    /// <summary>Who plays which role. Solo: one local player who can hop between roles, bots fill the rest.</summary>
    public static class TeamRoster
    {
        public static GameMode Mode
        {
            get => (GameMode)PlayerPrefs.GetInt("pld.mode", 0);
            set => PlayerPrefs.SetInt("pld.mode", (int)value);
        }

        /// <summary>Roles taken by remote players (online co-op); empty in solo.</summary>
        public static readonly bool[] Remote = new bool[4];

        public static bool IsHuman(CrewRole role) => role == RaceSession.LocalRole || Remote[(int)role];
        public static bool CanSwitchRoles => Mode == GameMode.Solo;

        /// <summary>Who decides the fuel load and the start tyre: the strategist, else the driver, else a bot.</summary>
        public static bool LocalDecidesSetup =>
            Mode == GameMode.Solo || RaceSession.LocalRole == CrewRole.Strategist ||
            (RaceSession.LocalRole == CrewRole.Driver && !IsHuman(CrewRole.Strategist));
    }

    /// <summary>Crew actions used by every screen; they all go through the transport.</summary>
    public static class TeamCommands
    {
        static ICommandTransport _transport;
        public static ICommandTransport Transport
        {
            get => _transport ??= new LocalTransport();
            set => _transport = value;
        }

        static void Send(CommandType t, int i = 0, float f = 0f, string s = null) =>
            Transport.Send(new TeamCommand { type = t, from = RaceSession.LocalRole, i = i, f = f, s = s });

        public static void CallBox(bool on) => Send(CommandType.CallBox, on ? 1 : 0);
        public static void NextCompound(TyreCompound c) => Send(CommandType.NextCompound, (int)c);
        public static void ChangeNose(bool on) => Send(CommandType.ChangeNose, on ? 1 : 0);
        public static void ChangeRearWing(bool on) => Send(CommandType.ChangeRearWing, on ? 1 : 0);
        public static void Order(TeamOrder o) => Send(CommandType.TeamOrder, (int)o);
        public static void Ers(ErsMode m) => Send(CommandType.ErsMode, (int)m);
        public static void Engine(EngineMode m) => Send(CommandType.EngineMode, (int)m);
        public static void BrakeBias(float delta) => Send(CommandType.BrakeBias, 0, delta);
        public static void Radio(string text, bool urgent = false) => Send(CommandType.Radio, urgent ? 1 : 0, 0f, text);
        public static void FixFault() => Send(CommandType.FixFault);
        public static void FaultMiss() => Send(CommandType.FaultMiss);
        public static void Station(CrewStation st) => Send(CommandType.SelectStation, (int)st);
        public static void SetupFuel(float kg) => Send(CommandType.SetupFuel, 0, kg);
        public static void SetupTyre(TyreCompound c) => Send(CommandType.SetupTyre, (int)c);
        public static void ConfirmSetup() => Send(CommandType.ConfirmSetup);
    }
}
