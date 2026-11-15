using System.Diagnostics;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Analyzers.Genetic.Abstracts;
using Genbox.FastData.Internal.Analysis.Analyzers.Genetic.Engine.Abstracts;
using Genbox.FastData.Internal.Analysis.Misc;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal.Analysis.Analyzers.Genetic.Engine;

internal sealed partial class GeneticEngine(GeneticEngineConfig config, IGene[] genes, ILogger logger)
{
    /// <summary>Runs the evolution process.</summary>
    /// <exception cref="InvalidOperationException">The population has fewer than two entities, or selection returned no parents.</exception>
    internal IEnumerable<Entity> Evolve<T>(ReadOnlySpan<T> data, Simulation<T> simulation, ISelection selection, ICrossOver crossOver, IMutation mutation, IReinsertion reinsertion, ITermination termination, IRandom random)
    {
        if (config.PopulationSize < 2)
            throw new InvalidOperationException("Population size must be at least 2.");

        //Create the initial population
        StaticArray<Entity> population = new StaticArray<Entity>(config.PopulationSize * 2);

        //We have a secondary list for the new population. We exchange the two arrays each generation
        StaticArray<Entity> newPopulation = new StaticArray<Entity>(config.PopulationSize * 2);

        for (int i = 0; i < config.PopulationSize; i++)
        {
            Entity p = new Entity(genes); // Clone the genes into each entity

            // Keep one unmutated entity as the analyzer's hot-start; the rest preserve population diversity.
            if (i != 0)
                p.ForceMutate(random);

            population.Add(ref p);
        }

        int generation = 0;

        //These lists are for reuse. We clear them each generation.
        List<int> parents = new List<int>(config.PopulationSize);
        MinHeap<Entity> heap = new MinHeap<Entity>(config.MaxReturned);

        double bestFitness = double.MinValue;

        do
        {
            LogGeneration(logger, generation);

            RunPopulation(data, population, simulation);

            for (int i = 0; i < population.Count; i++)
            {
                ref Entity entity = ref population[i];

                //Elites are carried over between generations, and crossover can recreate an existing entity. We only keep one of each.
                if (ContainsGenes(heap, ref entity))
                    continue;

                if (heap.Add(entity.Fitness, entity)) //This creates a copy, which is what we want, since we clear the population array
                {
                    if (logger.IsEnabled(LogLevel.Debug))
                        LogBetterCandidate(logger, entity.Fitness, entity.Tag, string.Join(", ", entity.Genes.AsEnumerable()));

                    bestFitness = entity.Fitness;
                }
            }

            generation++;

            //Termination of the simulation is given the generation and top fitness.
            //Makes it able to either terminate after a set generation, or when a certain fitness is reached
            if (termination.Process(generation, bestFitness))
                break;

            //Note: The algorithm here is derived from my understanding of genetics in biology.
            //      It might be different from established terminology in the comp.sci field

            //Selection is about picking ones that must survive. It starts with the entire population.
            //A selection process can return the same parent multiple times.
            selection.Process(population, parents, config.PopulationSize);

            Debug.Assert(parents.Count <= config.PopulationSize);

            //For simplicity, we assume an equal amount of parents in all our algorithms. We simply remove a parent to make it even.
            if (parents.Count % 2 != 0)
                parents.RemoveAt(parents.Count - 1);

            if (parents.Count == 0)
                throw new InvalidOperationException("There are no parents selected.");

            if (config.ShuffleParents)
                Shuffle(parents, random);

            //We then cross parents to combine their properties which becomes children. Children are put into the new population
            crossOver.Process(population, parents, newPopulation);

            //We add mutations to the children
            mutation.Process(newPopulation);

            //We re-add some of the parents to the new population.
            reinsertion.Process(population, newPopulation, config.PopulationSize);

            //Two parents produce one or two children. Together with death, it makes the population dwindle. To recuperate, we introduce repopulation
            Repopulate(newPopulation, config.PopulationSize, genes, random);

            //At this point, we switch new population with old population
            population.Clear();
            parents.Clear();
            (population, newPopulation) = (newPopulation, population);
        } while (true);

        return heap.Items.Select(x => x.Item2);
    }

    private static void Shuffle(List<int> list, IRandom random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static void Repopulate(StaticArray<Entity> population, int minPopulation, IGene[] genes, IRandom random)
    {
        while (population.Count < minPopulation)
        {
            Entity entity = new Entity(genes);
            entity.ForceMutate(random);
            population.Add(ref entity);
        }
    }

    private static bool ContainsGenes(MinHeap<Entity> heap, ref Entity entity)
    {
        foreach ((double _, Entity item) in heap.Items)
        {
            if (item.HasSameGenes(entity))
                return true;
        }

        return false;
    }

    private static void RunPopulation<T>(ReadOnlySpan<T> data, StaticArray<Entity> population, Simulation<T> simulation)
    {
        for (int i = 0; i < population.Count; i++)
            simulation(data, ref population[i]);
    }
}