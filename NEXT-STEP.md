# The next-step branch: what changed and why

This branch takes Steel AI from "trains on XOR and ten drawings" to "learns
handwriting from 60,000 real examples, then tunes itself to the way you draw."
Nothing here touches `main` until you merge it, so read through, run it, poke at it.

## Read this before you switch branches

This branch stops git from tracking `bin/`, `obj/` and `.vs/`. When you check it
out (or merge it), **git deletes those folders from your copy**, because as far as
git knows they're tracked on one side and gone on the other.

- `bin/` and `obj/` don't matter: the next build recreates them.
- `.vs/` holds your Visual Studio window layout and your **Copilot chat history**.
  If you want to keep those, close Visual Studio and copy the `.vs` folder
  somewhere safe first, then copy it back after you switch. From then on git
  ignores it, so it never gets committed or deleted again.

Your saved drawings were living in `bin\Debug\...\Data` and `bin\Release\...\Data`
(two different copies). Both are merged into `Data/my_custom_digits.csv` on this
branch, so nothing is lost.

## Try it

1. Open `Steel AI.slnx`. There are three projects now (see below).
2. Set **SteelAI.Console** as the startup project, pick **Download MNIST** from the
   run button's dropdown, run it once (about 11 MB).
3. Pick **Digits** and run. On a laptop it takes a few minutes. Watch the
   "accuracy on MNIST test" climb each epoch.
4. Set **Steel AI** as the startup project and run: the canvas opens. Tick
   **Collect** and draw what it asks for until every digit has 20. Then **Train**,
   draw something, **Predict**.

From a terminal in the repo folder:
```
dotnet run --project SteelAI.Console -- download-mnist
dotnet run --project SteelAI.Console -- digits
dotnet run --project SteelAI.Console -- xor --retrain --seed 1
dotnet test
```

## The six changes

### 1. Trainer.cs is now THE training loop
`Program.cs` (XOR) and `DigitsProgram.cs` each had their own copy of the
"forward, gradients, update" loop, and `Trainer.Train` wasn't called by anyone.
Now both call `Trainer.Train`, so a fix there fixes everything.

- **shuffle** really shuffles now. It reorders a list of positions (not the data
  itself) every epoch using Fisher-Yates. Why it matters: with one weight update per
  sample, the last samples of each epoch pull hardest. If they're always the same
  ones, the network leans toward them. Try `digits --no-shuffle` and compare.
- **seed** really works now. Same seed = same shuffle order every run. And
  `NeuralNetwork.WithSeed(seed, ...)` makes the starting weights repeatable too
  (all neurons now share one `Random` instead of each making its own). With both,
  two runs give identical results to the last decimal, so when you change the
  learning rate you know the change in accuracy came from the learning rate, not luck.
- XOR moved out of `Program.Main` into `XorProgram.cs` so both apps can run it.

### 2. Real data: MNIST, plus a tool to draw your own
Your network could only memorise ten pictures (one per digit), so it had nothing
to learn "what a 7 looks like in general" from. Now `digits` trains in two stages:

1. **MNIST** (60,000 digits by hundreds of people) teaches the general shapes.
2. **Your drawings**, mixed with some MNIST so it doesn't forget stage 1
   ("catastrophic forgetting" is the real name), tune it to your hand.

New pieces:
- `Data/DigitDataset.cs` loads MNIST's binary IDX files (straight from the `.gz`)
  or any `label,pixel0..pixel783` CSV, and can split off a test set.
- `Data/MnistDownloader.cs` fetches MNIST into `Data/mnist/` (git ignores it).
- It now reports accuracy on digits it **never trained on**: MNIST's 10,000 test
  digits, and 20% of your drawings once you have 50+. Accuracy on the training data
  mostly measures memory. Test accuracy measures skill.
- `DigitPreprocessor.cs` makes a canvas drawing look like an MNIST digit: crop to
  the ink, scale the long side to 20 px, center it by its center of mass in 28x28.
  Without this, a small 3 drawn in a corner looks like nothing the network has seen.
  Your existing drawings were run through it once so they match.
- **Collect mode** in the canvas: tick it and it asks for each digit in turn,
  showing "Draw a 7 (12 of 20 saved)", until every digit has 20. Draw them
  differently each time (big, small, slanted, sloppy). Variety is what it learns from.
- Canvas fixes along the way: drawings save to the repo's `Data` folder instead of
  `bin` (`DataPaths.cs` explains why); Save no longer writes a row labelled -1 when
  no digit is picked; Train runs in the background so the window doesn't freeze;
  buttons no longer sit on top of the drawing area; Predict shows the runner-up too.

Defaults: stage 1 is 3 epochs at learning rate 0.3, stage 2 is 10 epochs at 0.1,
64 hidden neurons, seed 25. Old positional args still work: `digits 5 128 0.2`.

### 3. A build check that actually checks
`.github/workflows/dotnet-desktop.yml` was Microsoft's template for packaging Store
apps. It needed a signing certificate and a packaging project, so it failed every
time. The new one builds all three projects, runs the tests, and runs XOR for real.

### 4. Git ignores build output
New `.gitignore`. `bin/`, `obj/`, `.vs/` and `*.user` files are no longer tracked.
Every build rewrites those files a little differently on every PC, which is exactly
what caused the "generated metadata" merge conflicts. It also keeps your Copilot
chat history out of a public repo. (Old commits still contain it; scrubbing history
is a separate, bigger job.)

### 5. XOR mode doesn't crash anymore
`OutputType` is `WinExe`, which means Windows starts the app with no console. XOR
wrote to the console and then called `Console.ReadKey()`, and `ReadKey` throws when
there's no console to read from.

- New project **SteelAI.Console** is a normal console app for XOR, digits and the
  download. It doesn't copy the network code: its `.csproj` links the same `.cs`
  files, so there's still one `Algorithm.cs`, one `Trainer.cs`.
- The Windows app opens the canvas by default. If you still start it with `xor`
  or `digits`, it asks Windows for a console window first (`AllocConsole`).
- Bonus: SteelAI.Console builds on any OS, which is what lets the tests run.

### 6. Tests
**SteelAI.Tests** (xUnit, run with `dotnet test` or Test Explorer): XOR learns,
the same seed gives identical weights, different seeds don't, shuffle loses nothing,
saved models load back identical, both file formats load, the split keeps every
digit, and the preprocessor centers a corner drawing. If a future change breaks
training, a test goes red before you notice it in the app.

## Project map
```
Steel AI.csproj          Windows app (canvas). WinExe, net8.0-windows
SteelAI.Console/         Console app: xor, digits, download-mnist. net8.0
SteelAI.Tests/           Automatic tests. net8.0
Algorithm.cs Layer.cs Neuron.cs NeuralNetwork.cs   the network
Trainer.cs               the one training loop
NetworkState.cs          save/load models as JSON
DataPaths.cs             where data and models live
DigitPreprocessor.cs     make drawings look like MNIST
XorProgram.cs            the XOR demo
Data/DigitDataset.cs     load MNIST / CSV, split
Data/DigitsProgram.cs    two-stage digit training
Data/MnistDownloader.cs  fetch MNIST
Data/my_custom_digits.csv  your drawings
```

## Ideas for after this
- The network uses sigmoid everywhere and squared error. Try softmax + cross-entropy
  on the output layer: it usually learns digits faster and its % confidences mean more.
- Mini-batches: average the gradient over 32 samples before updating.
- Rotate or shift your drawings a pixel or two to make extra training data for free.
