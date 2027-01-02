namespace conduit;

/// <summary>
/// Pushes requests through the Conduit system and publishes notifications to outlets. Depend on <see cref="IPump"/>
/// or <see cref="ISprinkler"/> instead when code needs only one of the two (ADR-0029).
/// </summary>
public interface IConduit : IPump, ISprinkler;
