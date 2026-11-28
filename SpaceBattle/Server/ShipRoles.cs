namespace SpaceBattle.Server;

public interface IMovable { void MoveForward(); }
public interface IRotatable { void TurnRight(); }
public interface IWeapon { void Shoot(); }
public interface ISupplyRequester { void RequestDelivery(); }
