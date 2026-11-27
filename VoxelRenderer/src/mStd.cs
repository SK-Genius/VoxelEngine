public static class mStd
{
	public delegate tRes tFunc<in t1, out tRes>(t1 a1);
	public delegate tRes tFunc<in t1, in t2, in t3, out tRes>(t1 a1, t2 a2, t3 a3);

	public delegate ref tValue tMeth<tValue>(ref tValue a);
	public delegate ref tValue tMeth<tValue, in t1>(ref tValue a, t1 a1);
	public delegate ref tValue tMeth<tValue, in t1, in t2, in t3, in t4>(ref tValue a, t1 a1, t2 a2, t3 a3, t4 a4);
	public delegate ref tValue tMeth<tValue, in t1, in t2, in t3, in t4, in t5>(
		ref tValue a,
		t1 a1,
		t2 a2,
		t3 a3,
		t4 a4,
		t5 a5
	);
}