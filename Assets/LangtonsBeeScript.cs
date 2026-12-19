using LangtonsBee;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using Rnd = UnityEngine.Random;

public partial class LangtonsBeeScript : MonoBehaviour
{
    public KMBombModule Module;
    public KMBombInfo BombInfo;
    public KMAudio Audio;

    public HexCell[] HexCells;
    public PetalButton[] PetalButtons;
    public KMSelectable[] ArrowSels;
    public KMSelectable SubmitSel;
    public KMSelectable ResetSel;
    public Material[] HexMats;
    public GameObject[] PetalObjs;
    public Bee Bee;

    private int _moduleId;
    private static int _moduleIdCounter = 1;
    private bool _moduleSolved;

    private readonly RotationOption[][] _hexColorCountTable = new RotationOption[4][]
    {
        new RotationOption[] { RotationOption._60Clockwise, RotationOption._120Clockwise, RotationOption._60Counterclockwise, RotationOption._120Counterclockwise },
        new RotationOption[] { RotationOption._120Clockwise, RotationOption._60Counterclockwise, RotationOption._120Counterclockwise, RotationOption._60Clockwise },
        new RotationOption[] { RotationOption._60Counterclockwise, RotationOption._120Counterclockwise, RotationOption._60Clockwise, RotationOption._120Clockwise },
        new RotationOption[] { RotationOption._120Counterclockwise, RotationOption._60Clockwise, RotationOption._120Clockwise, RotationOption._60Counterclockwise }
    };

    private Dictionary<ColorState, RotationOption> _movementDict = new Dictionary<ColorState, RotationOption>()
    {
        [ColorState.Wax] = RotationOption._60Clockwise,
        [ColorState.Nectar] = RotationOption._60Clockwise,
        [ColorState.Honey] = RotationOption._60Clockwise
    };
    private ColorState[] _shuffledColors;

    public class BeeIteration
    {
        public int GoalRotation;
        public ColorState GoalColor;
        public Hex Destination;
    }
    private List<BeeIteration> _iterations;

    private int[] _petals;
    private Hex _initialPosition;
    private int _initialRotation;

    public class BeeAction
    {
        public bool IsMovement;
        public int Rotation;
        public ColorState Color;
        public Hex Position;
    }
    private readonly List<BeeAction> _submittedActions = new List<BeeAction>();

    private void Start()
    {
        _moduleId = _moduleIdCounter++;
        do _shuffledColors = Enumerable.Range(0, HexCells.Length).Select(i => (ColorState)Rnd.Range(0, 3)).ToArray();
        while (Enumerable.Range(0, 3).Any(i => _shuffledColors.Count(c => (int)c == i) < 6));
        for (int i = 0; i < HexCells.Length; i++)
            SetHexButtonState(HexCells[i], _shuffledColors[i]);
        for (int i = 0; i < PetalButtons.Length; i++)
            PetalButtons[i].Selectable.OnInteract += PetalPress(i);
        for (int i = 0; i < ArrowSels.Length; i++)
            ArrowSels[i].OnInteract += ArrowPress(i);
        SubmitSel.OnInteract += SubmitPress;
        ResetSel.OnInteract += ResetPress;
        Module.OnActivate += () => StartCoroutine(RandomBuzzing());
        DoSetup();
    }

    private IEnumerator RandomBuzzing()
    {
        yield return new WaitForSeconds(Rnd.Range(4f, 7f));
        while (!_moduleSolved)
        {
            Audio.PlaySoundAtTransform("bzz", transform);
            yield return new WaitForSeconds(Rnd.Range(70f, 120f));
        }
    }

    private bool SubmitPress()
    {
        Audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, SubmitSel.transform);
        SubmitSel.AddInteractionPunch(0.5f);
        if (_moduleSolved)
            return false;

        LogSubmission();

        if (IsSubmissionCorrect())
        {
            Debug.LogFormat("[Langton's Bee #{0}] Submission correct. Module solved!", _moduleId);
            _moduleSolved = true;
            Module.HandlePass();
            Audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.CorrectChime, transform);
        }
        else
        {
            Debug.LogFormat("[Langton's Bee #{0}] Submission incorrect. Strike!", _moduleId);
            Module.HandleStrike();
            ResetPuzzle();
        }

        return false;
    }

    private bool ResetPress()
    {
        Audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, ResetSel.transform);
        ResetSel.AddInteractionPunch(0.5f);
        if (_moduleSolved)
            return false;

        ResetPuzzle();
        return false;
    }

    private KMSelectable.OnInteractHandler PetalPress(int i)
    {
        return delegate ()
        {
            Audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, PetalButtons[i].Selectable.transform);
            PetalButtons[i].Selectable.AddInteractionPunch(0.2f);
            if (_moduleSolved)
                return false;

            var position = new Hex(Bee.Q, Bee.R);
            var currentHex = HexCells.First(h => h.Q == Bee.Q && h.R == Bee.R);

            if (_petals[i] == 3)
            {
                var destination = position.GetNeighbor(Bee.Rotation);

                var nextHex = HexCells.FirstOrDefault(
                    h => h.Q == destination.Q && h.R == destination.R);

                if (nextHex == null) // attempted to move off the grid
                    return false;

                _submittedActions.Add(new BeeAction { IsMovement = true, Rotation = Bee.Rotation, Position = destination });

                Bee.Q = destination.Q;
                Bee.R = destination.R;

                Bee.transform.localPosition = new Vector3(nextHex.transform.localPosition.x, Bee.transform.localPosition.y, nextHex.transform.localPosition.z);
            }
            else
            {
                var color = (ColorState)_petals[i];
                SetHexButtonState(currentHex, color);
                _submittedActions.Add(new BeeAction { IsMovement = false, Rotation = Bee.Rotation, Color = color, Position = position });
            }

            return false;
        };
    }

    private KMSelectable.OnInteractHandler ArrowPress(int i)
    {
        return delegate ()
        {
            Audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, ArrowSels[i].transform);
            ArrowSels[i].AddInteractionPunch(0.5f);
            if (_moduleSolved)
                return false;

            Bee.Rotation = NormalizeRotation(Bee.Rotation + (i == 0 ? 1 : -1));
            Bee.transform.localEulerAngles = new Vector3(90, Bee.Rotation * 60f + 270f, 0);
            return false;
        };
    }

    private void SetHexButtonState(HexCell hexButton, ColorState state)
    {
        hexButton.State = state;
        hexButton.GetComponent<MeshRenderer>().material = HexMats[(int)state];
    }

    private void DoSetup()
    {
        // Random bee position
        var grid = new HashSet<Hex>(HexCells.Select(h => new Hex(h.Q, h.R)));
        var randomHex = HexCells.SelectMany(h =>
        {
            var hex = new Hex(h.Q, h.R);
            var neighbors = hex.Neighbors.Count(n => grid.Contains(n));
            return Enumerable.Repeat(h, neighbors * neighbors);
        }).ToArray().PickRandom();
        var rQ = randomHex.Q;
        var rR = randomHex.R;
        Bee.Q = rQ;
        Bee.R = rR;
        Bee.transform.localPosition = new Vector3(randomHex.transform.localPosition.x, Bee.transform.localPosition.y, randomHex.transform.localPosition.z);
        Bee.Rotation = Rnd.Range(0, 6);
        Bee.transform.localEulerAngles = new Vector3(90, Bee.Rotation * 60f + 270f, 0);
        _initialPosition = new Hex(Bee.Q, Bee.R);
        _initialRotation = Bee.Rotation;

        // Random petal configuration
        var petals = Enumerable.Range(0, 4).ToArray().Shuffle();
        _petals = petals.ToArray();
        for (int i = 0; i < PetalObjs.Length; i++)
            PetalObjs[i].GetComponent<MeshRenderer>().material = HexMats[petals[i]];

        // Determine ruleset
        var c = HexCells.GroupBy(h => h.State).GroupBy(g => g.Count()).OrderByDescending(g => g.Key).Select(g => g.Count() == 1 ? (int)g.First().Key : 3).First();
        _movementDict = Enumerable.Range(0, petals.Length).Where(i => petals[i] != 3).ToDictionary(i => (ColorState)petals[i], i => _hexColorCountTable[c][i]);

        // Calculate iterations
        _iterations = CalculateIterations();
        _submittedActions.Clear();

        // Logging
        LogPuzzle(petals);
    }

    private int GetRotationAmount(RotationOption rotation)
    {
        switch (rotation)
        {
            case RotationOption._60Clockwise:
                return 1;
            case RotationOption._120Clockwise:
                return 2;
            case RotationOption._60Counterclockwise:
                return -1;
            case RotationOption._120Counterclockwise:
                return -2;
            default:
                throw new ArgumentOutOfRangeException("rotation");
        }
    }

    private void ResetPuzzle()
    {
        for (int i = 0; i < HexCells.Length; i++)
            SetHexButtonState(HexCells[i], _shuffledColors[i]);

        Bee.Q = _initialPosition.Q;
        Bee.R = _initialPosition.R;

        var initialHex = HexCells.First(h => h.Q == Bee.Q && h.R == Bee.R);
        Bee.transform.localPosition = new Vector3(initialHex.transform.localPosition.x, Bee.transform.localPosition.y, initialHex.transform.localPosition.z);

        Bee.Rotation = _initialRotation;
        Bee.transform.localEulerAngles = new Vector3(90, Bee.Rotation * 60f + 270f, 0);

        _submittedActions.Clear();
    }

    private List<BeeIteration> CalculateIterations()
    {
        var iterations = new List<BeeIteration>();
        var grid = HexCells.ToDictionary(h => new Hex(h.Q, h.R), h => h.State);

        var position = new Hex(Bee.Q, Bee.R);
        var rotation = Bee.Rotation;

        var iterationCount = grid.Values.Count(c => c == grid[position]);

        for (int i = 0; i < iterationCount; i++)
        {
            var currentColor = grid[position];
            var turn = GetRotationAmount(_movementDict[currentColor]);
            rotation = NormalizeRotation(rotation + turn);

            var destination = position.GetNeighbor(rotation);
            while (!grid.ContainsKey(destination))
            {
                rotation = NormalizeRotation(rotation + (turn > 0 ? 1 : -1));
                destination = position.GetNeighbor(rotation);
            }
            var nextColor = (ColorState)(((int)currentColor + 1) % 3);

            iterations.Add(new BeeIteration { GoalRotation = rotation, GoalColor = nextColor, Destination = destination });
            grid[position] = nextColor;
            position = destination;
        }
        return iterations;
    }

    private int NormalizeRotation(int rotation)
    {
        return (rotation % 6 + 6) % 6;
    }

    private void LogPuzzle(int[] petals)
    {
        var orderedHexes = HexCells.OrderBy(h => h.R).ThenBy(h => h.Q).ToArray();
        var hexNumbers = orderedHexes.Select((h, i) => new { Hex = new Hex(h.Q, h.R), Number = i + 1 }).ToDictionary(h => h.Hex, h => h.Number);
        var directions = new[] { "W", "NW", "NE", "E", "SE", "SW" };

        Debug.LogFormat("[Langton's Bee #{0}] Initial grid:", _moduleId);
        foreach (var row in orderedHexes.GroupBy(h => h.R))
            Debug.LogFormat("[Langton's Bee #{0}] {1}", _moduleId, row.Select(h => h.State.ToString().Substring(0, 1)).ToArray().Join(" "));
        Debug.LogFormat("[Langton's Bee #{0}] Wax: {1}, Nectar: {2}, Honey: {3}", _moduleId,
            HexCells.Count(h => h.State == ColorState.Wax),
            HexCells.Count(h => h.State == ColorState.Nectar),
            HexCells.Count(h => h.State == ColorState.Honey));

        Debug.LogFormat("[Langton's Bee #{0}] Petals (N, E, S, W): {1}.", _moduleId, petals.Select(p => p == 3 ? "Advance" : ((ColorState)p).ToString()).ToArray().Join(", "));

        foreach (var rule in _movementDict)
        {
            var turn = GetRotationAmount(rule.Value);
            Debug.LogFormat("[Langton's Bee #{0}] {1}: {2} degrees {3}.", _moduleId, rule.Key, Math.Abs(turn * 60), turn > 0 ? "CW" : "CCW");
        }
        var position = new Hex(Bee.Q, Bee.R);
        Debug.LogFormat("[Langton's Bee #{0}] The bee starts on hex {1}, facing {2}.", _moduleId, hexNumbers[position], directions[Bee.Rotation]);
        Debug.LogFormat("[Langton's Bee #{0}] Required iterations: {1}.", _moduleId, _iterations.Count);
        for (int i = 0; i < _iterations.Count; i++)
        {
            var step = _iterations[i];
            Debug.LogFormat("[Langton's Bee #{0}] Iteration {1}: Face {2}, change hex {3} to {4}, advance to hex {5}.", _moduleId, i + 1, directions[step.GoalRotation], hexNumbers[position], step.GoalColor, hexNumbers[step.Destination]);
            position = step.Destination;
        }
    }

    private bool IsSubmissionCorrect()
    {
        if (_submittedActions.Count != _iterations.Count * 2)
            return false;

        var position = _initialPosition;

        for (int i = 0; i < _iterations.Count; i++)
        {
            var expected = _iterations[i];
            var recolor = _submittedActions[i * 2];
            var movement = _submittedActions[i * 2 + 1];

            if (recolor.IsMovement || !movement.IsMovement)
                return false;
            if (recolor.Rotation != expected.GoalRotation || movement.Rotation != expected.GoalRotation)
                return false;

            if (recolor.Color != expected.GoalColor || !recolor.Position.Equals(position))
                return false;

            if (!movement.Position.Equals(expected.Destination))
                return false;
            position = expected.Destination;
        }
        return Bee.Rotation == _iterations.Last().GoalRotation;
    }

    private void LogSubmission()
    {
        var orderedHexes = HexCells.OrderBy(h => h.R).ThenBy(h => h.Q).ToArray();
        var hexNumbers = orderedHexes.Select((h, i) => new { Hex = new Hex(h.Q, h.R), Number = i + 1 }).ToDictionary(h => h.Hex, h => h.Number);
        var directions = new[] { "W", "NW", "NE", "E", "SE", "SW" };
        Debug.LogFormat("[Langton's Bee #{0}] Submitted {1} actions; expected {2}.", _moduleId, _submittedActions.Count, _iterations.Count * 2);

        for (int i = 0; i < _submittedActions.Count; i++)
        {
            var action = _submittedActions[i];
            if (action.IsMovement)
                Debug.LogFormat("[Langton's Bee #{0}] Action {1}: Advanced to hex {2}, facing {3}.", _moduleId, i + 1, hexNumbers[action.Position], directions[action.Rotation]);
            else
                Debug.LogFormat("[Langton's Bee #{0}] Action {1}: Recolored hex {2} to {3}, facing {4}.", _moduleId, i + 1, hexNumbers[action.Position], action.Color, directions[action.Rotation]);
        }

        Debug.LogFormat("[Langton's Bee #{0}] Submitted final grid:", _moduleId);

        foreach (var row in orderedHexes.GroupBy(h => h.R))
            Debug.LogFormat("[Langton's Bee #{0}] {1}", _moduleId, row.Select(h => h.State.ToString()[0]).ToArray().Join(" "));

        Debug.LogFormat("[Langton's Bee #{0}] Final position: hex {1}, facing {2}.", _moduleId, hexNumbers[new Hex(Bee.Q, Bee.R)], directions[Bee.Rotation]);
    }

#pragma warning disable 0414
    private readonly string TwitchHelpMessage = "!{0} cw ccw [Rotate the bee.] | !{0} wax nectar honey [Recolor the current hexagon.] !{0} advance [Move the bee forward.] | !{0} reset [Reset to the initial position.] | !{0} submit [Submit the current input.]";
#pragma warning restore 0414

    private IEnumerator ProcessTwitchCommand(string command)
    {
        command = command.Trim().ToLowerInvariant();
        var m = Regex.Match(command, @"^\s*submit\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (m.Success)
        {
            yield return null;
            SubmitSel.OnInteract();
            yield break;
        }
        m = Regex.Match(command, @"^\s*reset\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (m.Success)
        {
            yield return null;
            ResetSel.OnInteract();
            yield break;
        }

        var commands = command.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        var list = new List<KMSelectable>();

        foreach (var c in commands)
        {
            switch (c)
            {
                case "cw":
                case "clockwise":
                    list.Add(ArrowSels[0]);
                    break;
                case "ccw":
                case "counterclockwise":
                case "counter-clockwise":
                    list.Add(ArrowSels[1]);
                    break;
                case "w":
                case "wax":
                    list.Add(PetalButtons[Array.IndexOf(_petals, (int)ColorState.Wax)].Selectable);
                    break;
                case "n":
                case "nectar":
                    list.Add(PetalButtons[Array.IndexOf(_petals, (int)ColorState.Nectar)].Selectable);
                    break;
                case "h":
                case "honey":
                    list.Add(PetalButtons[Array.IndexOf(_petals, (int)ColorState.Honey)].Selectable);
                    break;
                case "a":
                case "advance":
                case "f":
                case "forward":
                case "m":
                case "move":
                    list.Add(PetalButtons[Array.IndexOf(_petals, 3)].Selectable);
                    break;
                default:
                    yield return "sendtochaterror Invalid command “" + c + "”";
                    yield break;
            }
            if (list.Count == 0)
                yield break;

            yield return null;

            foreach (var p in list)
            {
                p.OnInteract();
                yield return new WaitForSeconds(0.1f);
            }
        }
    }

    private IEnumerator TwitchHandleForcedSolve()
    {
        if (!IsProgressCorrect())
        {
            ResetSel.OnInteract();
            yield return new WaitForSeconds(0.1f);
        }

        var startIteration = _submittedActions.Count / 2;
        var alreadyRecolored = _submittedActions.Count % 2 == 1;
        for (int i = startIteration; i < _iterations.Count; i++)
        {
            var iteration = _iterations[i];
            while (Bee.Rotation != iteration.GoalRotation)
            {
                var diff = NormalizeRotation(iteration.GoalRotation - Bee.Rotation);
                ArrowSels[diff <= 3 ? 0 : 1].OnInteract();
                yield return new WaitForSeconds(0.05f);
            }
            if (i != startIteration || !alreadyRecolored)
            {
                PetalButtons[Array.IndexOf(_petals, (int)iteration.GoalColor)].Selectable.OnInteract();
                yield return new WaitForSeconds(0.1f);
            }
            PetalButtons[Array.IndexOf(_petals, 3)].Selectable.OnInteract();
            yield return new WaitForSeconds(0.15f);
        }
        while (Bee.Rotation != _iterations.Last().GoalRotation)
        {
            var diff = NormalizeRotation(_iterations.Last().GoalRotation - Bee.Rotation);
            ArrowSels[diff <= 3 ? 0 : 1].OnInteract();
            yield return new WaitForSeconds(0.05f);
        }
        SubmitSel.OnInteract();
    }

    private bool IsProgressCorrect()
    {
        if (_submittedActions.Count > _iterations.Count * 2)
            return false;

        var position = _initialPosition;
        for (int i = 0; i < _submittedActions.Count; i++)
        {
            var action = _submittedActions[i];
            var expected = _iterations[i / 2];
            if (action.Rotation != expected.GoalRotation)
                return false;
            if (i % 2 == 0)
            {
                if (action.IsMovement || action.Color != expected.GoalColor || !action.Position.Equals(position))
                    return false;
            }
            else
            {
                if (!action.IsMovement || !action.Position.Equals(expected.Destination))
                    return false;
                position = expected.Destination;
            }
        }
        return true;
    }
}
